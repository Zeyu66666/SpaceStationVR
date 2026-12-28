Shader "StarInspector/First Light"
{
    Properties
    {
        [PerRendererData] _MainTex ("Graphic",2D)="white"{}
        _Day ("Photographic albedo",2D)="gray"{}
        _Cities ("Night lights",2D)="black"{}
        _Clouds ("Water vapour",2D)="white"{}
        _Aspect ("Display aspect",Float)=1.777778
        _Clock ("Motion time",Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off Cull Off ZTest [unity_GUIZTestMode]
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 col:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_Day); SAMPLER(sampler_Day);
            TEXTURE2D(_Cities); SAMPLER(sampler_Cities);
            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            float _Clock,_Aspect;

            Output vert(Input v)
            {
                Output o=(Output)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(v.vertex.xyz);
                o.uv=v.uv;
                o.col=v.color;
                return o;
            }
            float3 hash(float2 p)
            {
                float3 u=frac(p.xyx*float3(.1031,.11369,.13787));
                u+=dot(u,u.yzx+19.19);
                return frac((u.xxy+u.yzz)*u.zyx);
            }
            half3 stars(float2 cell,float density)
            {
                float3 r=hash(floor(cell));
                float2 d=frac(cell)-.09-r.xy*.82;
                float w=lerp(.016,.062,r.z*r.z*r.z);
                float source=exp2(-dot(d,d)/(w*w));
                return lerp(half3(.45,.71,1),half3(1,.77,.53),r.x*r.x) * (source * smoothstep(density,1.,r.z));
            }
            float2 mapUV(float3 n)
            {
                float3 pole=float3(.217,.448,-.8673);
                float3 east=normalize(cross(float3(0,0,1),pole));
                float3 zero=normalize(cross(pole,east));
                return float2(.792+atan2(dot(n,east),dot(n,zero))*.159154943+_Clock*.000081,
                              .5+asin(clamp(dot(n,pole),-.99999,.99999))*.318309886);
            }
            void sphereGrad(float2 uv,float sharp,out float2 dx,out float2 dy)
            {
                dx=ddx(uv);
                dy=ddy(uv);
                dx.x=frac(dx.x+.5)-.5;
                dy.x=frac(dy.x+.5)-.5;
                dx*=sharp;
                dy*=sharp;
            }
            float clouds(float2 tc,float2 dx,float2 dy)
            {
                float weather=SAMPLE_TEXTURE2D_GRAD(_Clouds,sampler_Clouds,tc+float2(.00011*_Clock,0),dx,dy).r;
                float2 fine=float2(tc.x*13.4+tc.y*2.7,sin(tc.y*11.17+tc.x*3.8)*.35+.5);
                float haze=SAMPLE_TEXTURE2D(_Clouds,sampler_Clouds,fine).r;
                return saturate(weather*1.16+(haze-.22)*(.14+.39*weather));
            }
            half4 frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=i.uv;
                float time=_Clock;
                float aspect=clamp(_Aspect,.68,3.7);
                float2 field=(uv-.5)*float2(aspect,1.);
                float2 center=float2(min(.551*aspect,1.20),-1.052);
                float2 p=field-center;
                float radius=1.18;
                float edge=length(p)-radius;
                float2 q=p/radius;
                float3 n=normalize(float3(q,sqrt(saturate(1-dot(q,q)))));
                float3 sun=normalize(float3(-.241,.973,-.83));
                float altitude=dot(n,sun);
                float3 sunPosition=normalize(float3(-.242,.97,0));
                float2 delta=p-sunPosition.xy*radius;
                float sd=length(delta);
                half3 sky=half3(.00055,.00122,.00475)+half3(.001,.004,.008)*(1.-smoothstep(.1,.86,uv.y));
                sky+=stars(field*36.+1.51,.94)*.57+stars(field*74.+.51,.93)*.16;
                float2 tc=mapUV(n);
                float2 tdx,tdy; sphereGrad(tc,.72,tdx,tdy);
                float2 top=mapUV(normalize(float3(q,sqrt(saturate(1.0033-dot(q,q))))));
                float2 cdx,cdy; sphereGrad(top,.72,cdx,cdy);
                half3 earth=SAMPLE_TEXTURE2D_GRAD(_Day,sampler_Day,tc,tdx,tdy).rgb;
                half3 cities=SAMPLE_TEXTURE2D_GRAD(_Cities,sampler_Cities,tc,tdx,tdy).rgb;
                half cover=clouds(top,cdx,cdy);
                half shade=clouds(mapUV(normalize(n+sun*.0038)),cdx,cdy);
                half gradient=cover-clouds(mapUV(normalize(n+sun*.001)),cdx,cdy);
                half water=smoothstep(.009,.062,earth.b-max(earth.r,earth.g));
                half3 ground=lerp(earth*1.03,half3(.005,.027,.062),water*.82);
                ground*=1-.59*shade;
                half3 stratus=half3(.75,.838,.96)*max(.13,.68+gradient*1.43);
                half3 surface=lerp(ground,stratus,cover);
                float lit=smoothstep(-.071,.145,altitude);
                half3 rays=lerp(half3(1,.381,.119),half3(.98,.958,1),saturate((altitude+.012)*2.6));
                half3 planet=surface*(.024+lit*rays*(.137+pow(saturate(altitude),.63)*1.13));
                planet+=cities*half3(3.11,1.39,.429)*(1-lit)*(1-.66*cover);
                planet+=half3(.0013,.005,.014)+half3(.009,.058,.155)*pow(1-saturate(n.z),1.92);
                float haze=exp2(-abs(edge)*41);
                float scatter=exp2(-abs(edge)*141);
                half3 colour=lerp(planet,sky,smoothstep(-.001,.001,edge));
                colour+=half3(.022,.168,.48)*haze+half3(.21,.525,1.23)*scatter;
                colour+=half3(.8,1.,1.16)*exp2(-abs(edge)*520);
                colour+=half3(1.,.344,.093)*(.13*exp(-5.7*sd)+.38*exp(-19*sd)+1.5*exp(-63*sd));
                colour+=half3(1.,.803,.556)*(.42*exp(-590*abs(delta.y)-10*abs(delta.x))+1.55*exp2(-sd*111));
                float vignette=1.-.49*smoothstep(.41,.87,length((uv-.51)*float2(1.34,1.)));
                colour*=vignette;
                float east=smoothstep(.23,.61,uv.x);
                half3 nearBlack=half3(.0015,.0048,.0114)+half3(.0031,.008,.013)*uv.y;
                colour=lerp(nearBlack,colour,.15+.85*east);
                colour=lerp(nearBlack*.53,colour,smoothstep(.0,.262,uv.y)*.83+.17);
                return half4(colour*i.col.rgb,i.col.a);
            }
            ENDHLSL
        }
    }
}
