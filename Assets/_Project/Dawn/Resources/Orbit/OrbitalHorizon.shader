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
        _Pole ("North pole",Vector)=(0,.43837,-.898794,0)
        _Polar ("Auroral pass",Float)=0
        _Longitude ("Longitude at epoch",Float)=.835
        _Drift ("Ground track",Float)=.00008
        [HideInInspector] _ZenithView ("Airlock aperture",Float)=0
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
                float4 _Sun, _Pole;
                float _Polar, _Longitude;
                float _Drift;
                float _ZenithView;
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
                float3 pole=_Pole.xyz;
                float3 equator=float3(0,-pole.z,pole.y);
                return float2(atan2(-p.x,dot(p,equator))*.15915494+_Longitude+_Time.y*_Drift,
                              .5+asin(clamp(dot(p,pole),-.999999,.999999))*.31830989);
            }
            void sphereGrad(float2 uv,float sharp,out float2 dx,out float2 dy)
            {
                dx=ddx(uv);
                dy=ddy(uv);
                // Wrap longitude derivatives across the atan2 +-0.5 seam to prevent a 1x1 blurry mip seam.
                dx.x=frac(dx.x+.5)-.5;
                dy.x=frac(dy.x+.5)-.5;
                dx*=sharp;
                dy*=sharp;
            }
            float weather(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_Clouds,sampler_Clouds,uv).r;
            }
            float weatherGrad(float2 uv,float2 dx,float2 dy)
            {
                return SAMPLE_TEXTURE2D_GRAD(_Clouds,sampler_Clouds,uv,dx,dy).r;
            }
            float cloudDepth(float2 p,float2 flow,float2 dx,float2 dy)
            {
                // Erode the broad satellite coverage with small fronts and cirrus filaments.
                float2 u=p+flow*.00043;
                float a=weatherGrad(u,dx,dy);
                float2 q=mul(float2x2(7.6,-2.1,6.2,8.9),p);
                float b=weather(float2(q.x+flow.x*.008,.5+.30*sin(3.14159*q.y+flow.y*.016)));
                #if defined(SHADER_API_MOBILE)
                float c=SAMPLE_TEXTURE2D(_Fine,sampler_Fine,p*float2(168.,88.)+flow*.02).r;
                return saturate(a*.75+(b-.145)*(.30+a*.44)+(c-.45)*.22+.024);
                #else
                float2 hi=mul(float2x2(-41.0,-12.8,22.1,-38.4),p);
                float c=weather(float2(hi.x+flow.x*.014,.5+.24*sin(3.14159*hi.y+flow.y*.025)));
                return saturate(a*.73+(b-.145)*(.32+a*.46)+(c-.22)*.26+.026);
                #endif
            }
            half4 frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 origin=(GetCameraPositionWS()-TransformObjectToWorld(float3(0,0,0)))/_Radius;
                float3 ray=normalize(i.world-GetCameraPositionWS());
                // The cabin and EVA rigs occupy different spaces. Reorient the
                // per-eye sight line at the zenith aperture into the orbital frame.
                UNITY_BRANCH if(_ZenithView>.5)
                {
                    origin=float3(0,.904667,.588);
                    ray=float3(ray.x,.418*ray.y+.90844*ray.z,-.90844*ray.y+.418*ray.z);
                }
                float3 sun=normalize(_Sun.xyz);
                float t=-dot(ray,origin);
                float3 closest=origin+ray*t;
                float d2=dot(closest,closest);
                float h=sqrt(d2)-1;
                UNITY_BRANCH if(_ZenithView>.5 && (h>.026 || t<0))
                {
                    float2 sky=ray.xy*91.;
                    float2 id=floor(sky);
                    float3 seed=frac(float3(id.xyx)*float3(.1031,.1030,.0973));
                    seed+=dot(seed,seed.yxz+33.33);
                    float3 hash=frac((seed.xxy+seed.yzz)*seed.zyx);
                    float2 d=frac(sky)-(.12+.76*hash.xy);
                    float star=step(.90,hash.z)*exp(-dot(d,d)*74.)*(.34+6.*(hash.z-.9));
                    return half4(half3(.0007,.0014,.004)+star*half3(.76,.88,1.),1.);
                }
                // Analytic intersections remove polygonal silhouettes and keep both eyes in agreement.
                float3 normal=normalize(closest-ray*sqrt(saturate(1.-d2)));
                float3 top=normalize(closest-ray*sqrt(max(0.,1.00345-d2)));
                float elevation=dot(normal,sun);
                float ndv=saturate(dot(normal,-ray));
                float day=smoothstep(-.08,.16,elevation);
                float sunward=saturate(dot(ray,sun));
                float2 uv=coords(normal);
                float2 ldx,ldy; sphereGrad(uv,.72,ldx,ldy);
                float2 cloudUV=coords(top);
                float2 cdx,cdy; sphereGrad(cloudUV,.72,cdx,cdy);
                float2 wind=SAMPLE_TEXTURE2D(_Fine,sampler_Fine,cloudUV*float2(96.,49.)).rg-.5;
                float density=cloudDepth(cloudUV,wind,cdx,cdy);
                float2 ds=(coords(normalize(top+sun*.00062))-cloudUV);
                #if defined(SHADER_API_MOBILE)
                float2 baseUV=cloudUV+wind*.00043;
                float edge=weatherGrad(baseUV,cdx,cdy)-weatherGrad(baseUV+ds,cdx,cdy);
                float2 shadowUV=coords(normalize(normal+sun*(.00152/max(.18,elevation))));
                float shade=weatherGrad(shadowUV+wind*.00043,cdx,cdy)*.86;
                #else
                float edge=density-cloudDepth(cloudUV+ds,wind,cdx,cdy);
                float2 shadowUV=coords(normalize(normal+sun*(.00152/max(.18,elevation))));
                float shade=cloudDepth(shadowUV,wind,cdx,cdy);
                #endif
                half3 land=SAMPLE_TEXTURE2D_GRAD(_Day,sampler_Day,uv,ldx,ldy).rgb;
                half3 night=SAMPLE_TEXTURE2D_GRAD(_Cities,sampler_Cities,uv,ldx,ldy).rgb;
                float landNoise=SAMPLE_TEXTURE2D(_Fine,sampler_Fine,uv*float2(436,231)).x-.5;
                half sea=smoothstep(.015h,.10h,land.b-max(land.r,land.g));
                half3 reflection=half3(1,.72,.39)*pow(saturate(dot(reflect(ray,normal),sun)),110)*sea;
                half3 sunColor=lerp(half3(1,.34,.095),half3(1,.95,.87),saturate((elevation+.08)*2.48));
                half3 surface=lerp(land*(1+landNoise*.31),half3(.008,.039,.081),sea*.76h);
                half flux=(.085+pow(max(.0,elevation),.68)*1.25)*day;
                half3 radiance=surface*(.017+sunColor*flux)*(1-.79*saturate(shade*1.6));
                radiance+=reflection*(1-shade)*flux*1.8;
                // Keep settlement patterns tied to the atlas. The cloud blend below occludes them.
                half city=max(night.r,night.g);
                half dark=1-smoothstep(-.085,.044,elevation);
                half3 lights=night*(1-day)*smoothstep(.022,.48,city)*1.52;
                lights+=half3(.42,.248,.111)*dark*night.r*smoothstep(.008,.19,city);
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
                // Oxygen emission at 90 km. Limit the optical path to the narrow tangent,
                // leaving the original solar limb and day-side colour balance intact.
                float air=1-smoothstep(3.,17.,abs(altitude-90.));
                radiance+=half3(.004,.036,.019)*air*(.21+.79*dark);
                UNITY_BRANCH if(_Polar>.5 && h>.010 && h<.026 && elevation<.21)
                {
                    // Evaluate the geomagnetic oval at the tangent footpoint. A ray/shell
                    // intersection here used to give an infinite slope at the upper limb.
                    float3 footPoint=normalize(closest);
                    // Displaced geomagnetic pole. Keep the cartographic pole off the visible cap
                    // so the original equirectangular chart is never viewed down its singularity.
                    const float3 magnetic=float3(0,.993572,.113203);
                    float latitude=abs(dot(footPoint,magnetic));
                    float lon=atan2(-footPoint.x,dot(footPoint,float3(0,-magnetic.z,magnetic.y)));
                    float drift=lon*17.+_Time.y*.047;
                    float fold=sin(drift)+.35*sin(2.64*drift+.7);
                    float oval=1-smoothstep(.006,.049,abs(latitude-.915-.012*fold));
                    float bearing=lon*109.+fold*4.3+(altitude-105.)*.013;
                    float fan=sin(bearing*.38+_Time.y*.09);
                    float strand=.5+.5*sin(bearing+.88*fan);
                    float baseKm=91.+8.*fold+5.*fan;
                    float edgeKm=altitude-baseKm;
                    float skirt=smoothstep(-8.,5.,edgeKm)*(1-smoothstep(6.,58.+15.*fan,edgeKm));
                    float threads=(.21+.56*strand*strand+.21*fan)*(.80+.20*sin(bearing*4.4));
                    float emission=oval*max(0.,threads)*skirt*(1-smoothstep(-.045,.21,elevation));
                    half3 oxygen=lerp(half3(.018,.26,.123),half3(.059,.063,.043),smoothstep(9.,56.,edgeKm));
                    radiance+=oxygen*emission;
                }
                radiance*=1-smoothstep(.021,.026,h);
                return half4(max(radiance,0),1);
            }
            ENDHLSL
        }
    }
}
