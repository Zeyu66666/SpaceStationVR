Shader "StarInspector/Dawn orbit chart"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite",2D)="white"{}
        _Day ("Albedo",2D)="gray"{}
        _Cities ("Lights",2D)="black"{}
        _Clouds ("Clouds",2D)="white"{}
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
            struct app { float4 pos:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct data { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 col:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            TEXTURE2D(_Day); SAMPLER(sampler_Day);
            TEXTURE2D(_Cities); SAMPLER(sampler_Cities);
            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            data vert(app v)
            {
                data o=(data)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(v.pos.xyz);
                o.uv=v.uv;
                o.col=v.color;
                return o;
            }
            float random(float2 p){ return frac(52.982 * frac(dot(p,float2(.06711,.005837)))); }
            half4 frag(data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv=i.uv;
                float2 p=(uv-float2(.887,.286))*float2(1.702,1.);
                float radius=.568;
                float d=length(p)-radius;
                float2 xy=p/radius;
                float3 n=normalize(float3(xy,sqrt(saturate(1-dot(xy,xy)))));
                float2 tc=float2(atan2(n.x,n.z)*.15915494+.895+_Time.y*.00087,.5+asin(clamp(n.y,-.9999,.9999))*.31831);
                float3 light=normalize(float3(-.91,.71,-.66));
                float lit=dot(n,light);
                half3 earth=SAMPLE_TEXTURE2D(_Day,sampler_Day,tc).rgb;
                half3 cities=SAMPLE_TEXTURE2D(_Cities,sampler_Cities,tc).rgb;
                float c=SAMPLE_TEXTURE2D(_Clouds,sampler_Clouds,tc+float2(_Time.y*.0003,0)).r;
                half3 planet=lerp(earth*1.28,half3(.76,.913,1),saturate(c*1.37));
                planet=planet*(saturate(lit)*1.11+.028)+half3(.001,.004,.013);
                planet+=cities*half3(2.54,1.26,.56)*(1-smoothstep(-.11,.19,lit))*(1-c*.65);
                planet+=half3(.02,.105,.225)*pow(saturate(1-n.z),2.2);
                float2 cells=uv*float2(162.,101.);
                float star=smoothstep(.93,.999,random(floor(cells)))*(1.-smoothstep(.02,.22,length(frac(cells)-.5)));
                half3 sky=half3(.0018,.005,.013)+half3(.32,.65,.96)*star;
                half3 col=lerp(planet,sky,smoothstep(-.002,.0015,d));
                col+=half3(.11,.41,.89)*exp(-abs(d)*46.)+half3(.68,.89,1)*exp(-abs(d)*234.);
                float2 sun=p-float2(-.421,.381);
                col+=half3(1,.42,.08)*(.047/(.030+length(sun)*2.3)+1.42*exp(-54.*length(sun)));
                col+=half3(1,.69,.34)*.27*exp(-540*abs(sun.y)-8*abs(sun.x));
                // Ground track and a moving position fix on the chart.
                float t=_Time.y*.075;
                float2 orbit=mul(float2x2(.79,-.613,.613,.79),p);
                float track=length(orbit*float2(1,2.78));
                float2 beacon=orbit-float2(cos(t),sin(t)/2.78)*.739;
                float b=length(beacon);
                col+=half3(.20,.59,.92)*.55*(1-smoothstep(.001,.005,abs(track-.739)));
                col+=half3(1,.67,.24)*(saturate(1-b*65.)+exp(-70.*b)+.52*exp(-580.*abs(b-.022)));
                float fade=smoothstep(.31,.65,uv.x)*smoothstep(.155,.46,uv.y)*(1-smoothstep(.90,1.,uv.y));
                col=lerp(half3(.003,.009,.018)+half3(.004,.011,.019)*uv.y,col,fade);
                return half4(col,i.col.a);
            }
            ENDHLSL
        }
    }
}