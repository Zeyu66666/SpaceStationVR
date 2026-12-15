Shader "StarInspector/OrbitalHorizon"
{
    Properties
    {
        _Day ("Surface",2D)="black"{}
        _Clouds ("Weather",2D)="black"{}
        _Cities ("Night",2D)="black"{}
        _Fine ("Relief",2D)="gray"{}
        _Radius ("Earth radius", Float)=150
        _Sun ("Sun",Vector)=(.52,.455,-.714,0)
        _Drift ("Ground track",Float)=.00008
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Geometry+470" "RenderType"="Opaque"}
        Pass
        {
            Name "Orbit"
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Day); SAMPLER(sampler_Day);
            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            TEXTURE2D(_Cities); SAMPLER(sampler_Cities);
            TEXTURE2D(_Fine); SAMPLER(sampler_Fine);
            CBUFFER_START(UnityPerMaterial)
                float _Radius;
                float4 _Sun;
                float _Drift;
            CBUFFER_END
            struct MeshInput
            {
                float3 pos:POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Data
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Data vert(MeshInput v)
            {
                Data o=(Data)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world=TransformObjectToWorld(v.pos);
                o.pos=TransformWorldToHClip(o.world);
                return o;
            }
            float2 coords(float3 p)
            {
                // Tangent facing east, north tilted 26 degrees above the local latitude.
                float3 pole=float3(.0,.43837,-.898794);
                float3 equator=float3(0,.898794,.43837);
                return float2(atan2(-p.x,dot(p,equator))*.15915494+.835+_Time.y*_Drift,
                              .5+asin(clamp(dot(p,pole),-.999999,.999999))*.31830989);
            }
            float weather(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_Clouds,sampler_Clouds,uv).r;
            }
            float cloudDepth(float2 p,float2 flow)
            {
                // Erode the broad satellite coverage with small fronts and cirrus filaments.
                float2 u=p+flow*.00043;
                float a=weather(u);
                float2 q=mul(float2x2(7.6,-2.1,6.2,8.9),p);
                float b=weather(float2(q.x+flow.x*.008,.5+.30*sin(3.14159*q.y+flow.y*.016)));
                float2 hi=mul(float2x2(-41.0,-12.8,22.1,-38.4),p);
                float c=weather(float2(hi.x+flow.x*.014,.5+.24*sin(3.14159*hi.y+flow.y*.025)));
                return saturate(a*.73+(b-.145)*(.32+a*.46)+(c-.22)*.26+.026);
            }
            half4 frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 origin=(GetCameraPositionWS()-TransformObjectToWorld(float3(0,0,0)))/_Radius;
                float3 ray=normalize(i.world-GetCameraPositionWS());
                float3 sun=normalize(_Sun.xyz);
                float t=-dot(ray,origin);
                float3 closest=origin+ray*t;
                float d2=dot(closest,closest);
                float h=sqrt(d2)-1;
                // Analytic intersections remove polygonal silhouettes and keep both eyes in agreement.
                float3 normal=normalize(closest-ray*sqrt(saturate(1.-d2)));
                float3 top=normalize(closest-ray*sqrt(max(0.,1.00345-d2)));
                float elevation=dot(normal,sun);
                float ndv=saturate(dot(normal,-ray));
                float day=smoothstep(-.08,.16,elevation);
                float sunward=saturate(dot(ray,sun));
                float2 uv=coords(normal);
                float2 cloudUV=coords(top);
                float2 wind=SAMPLE_TEXTURE2D(_Fine,sampler_Fine,cloudUV*float2(96.,49.)).rg-.5;
                float density=cloudDepth(cloudUV,wind);
                float2 ds=(coords(normalize(top+sun*.00062))-cloudUV);
                float edge=density-cloudDepth(cloudUV+ds,wind);
                float2 shadowUV=coords(normalize(normal+sun*(.00152/max(.18,elevation))));
                float shade=cloudDepth(shadowUV,wind);
                half3 land=SAMPLE_TEXTURE2D(_Day,sampler_Day,uv).rgb;
                half3 night=SAMPLE_TEXTURE2D(_Cities,sampler_Cities,uv).rgb;
                float landNoise=SAMPLE_TEXTURE2D(_Fine,sampler_Fine,uv*float2(436,231)).x-.5;
                half sea=smoothstep(.015h,.10h,land.b-max(land.r,land.g));
                half3 reflection=half3(1,.72,.39)*pow(saturate(dot(reflect(ray,normal),sun)),110)*sea;
                half3 sunColor=lerp(half3(1,.34,.095),half3(1,.95,.87),saturate((elevation+.08)*2.48));
                half3 surface=lerp(land*(1+landNoise*.31),half3(.008,.039,.081),sea*.76h);
                half flux=(.085+pow(max(.0,elevation),.68)*1.25)*day;
                half3 radiance=surface*(.017+sunColor*flux)*(1-.79*saturate(shade*1.6));
                radiance+=reflection*(1-shade)*flux*1.8;
                half3 lights=night*(1-day)*smoothstep(.022,.48,max(night.r,night.g))*1.52;
                radiance+=lights;
                half3 whitecap=half3(.028,.045,.082)*(.28+.72*day)+
                    flux*sunColor*(.61+.43*saturate(density*2)+clamp(edge*1.84,-.41,.7));
                half opacity=smoothstep(.045,.65,density);
                radiance=lerp(radiance,whitecap,opacity);
                // Path through the illuminated shell increases towards a tangent ray.
                float grazing=pow(saturate(1-ndv),5.25);
                half3 haze=lerp(half3(.003,.009,.019),half3(.135,.345,.64),day);
                radiance=lerp(radiance,haze,(.063+.79*grazing));
                float altitude=max(0,h)*6371;
                float rim=exp(-altitude*.082)*(.36+.64*day);
                float warm=pow(sunward,13);
                half3 tangent=lerp(half3(.078,.41,.99),half3(1,.475,.128),warm);
                half3 scatter=tangent*rim+half3(.031,.116,.365)*exp(-altitude*.024);
                scatter+=half3(1,.8,.48)*exp(-altitude*.16)*(.25+warm*2.3);
                radiance=lerp(radiance,scatter,smoothstep(-.0026,.00014,h));
                radiance+=half3(1,.49,.19)*warm*.06*day;
                radiance*=1-smoothstep(.021,.026,h);
                return half4(max(radiance,0),1);
            }
            ENDHLSL
        }
    }
}