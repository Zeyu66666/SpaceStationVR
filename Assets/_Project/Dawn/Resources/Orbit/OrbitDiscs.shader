Shader "StarInspector/OrbitDiscs"
{
    Properties
    {
        _Lroc ("LRO reflectance", 2D)="gray"{}
        _Lola ("LOLA elevation", 2D)="gray"{}
        _Sun ("Direction to Sun", Vector)=(.52,.455,-.714,0)
        _Moon ("Direction to Moon", Vector)=(-.28,.30,-.91,0)
        _Escort ("Companion and blink", Vector)=(.16,.35,-.92,0)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-80"}
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        TEXTURE2D(_Lroc); SAMPLER(sampler_Lroc);
        TEXTURE2D(_Lola); SAMPLER(sampler_Lola);
        CBUFFER_START(UnityPerMaterial)
            float4 _Sun, _Moon, _Escort;
            float4 _Lola_TexelSize;
        CBUFFER_END

        float relief(float2 uv)
        {
            return SAMPLE_TEXTURE2D_LOD(_Lola,sampler_Lola,uv,0).r;
        }

        // Lunar nearside in equirectangular LRO coordinates. Tangents are expressed in the
        // station's inertial frame so the bright cusp points to the same sun from every eye.
        half4 lunar(float2 xy, float pixelSize, bool detail)
        {
            float r2=dot(xy,xy);
            float coverage=1-smoothstep(1-pixelSize,1+pixelSize,r2);
            float z=sqrt(saturate(1-r2));
            float2 uv=float2(.5+atan2(xy.x,max(.0001,z))*.15915494,
                             .5+asin(clamp(xy.y,-.99999,.99999))*.31830989);
            float3 right=normalize(cross(float3(0,1,0),_Moon.xyz));
            float3 north=cross(_Moon.xyz,right);
            float3 n=normalize(right*xy.x+north*xy.y-_Moon.xyz*z);
            float elevation=dot(n,_Sun.xyz);
            float sunlit=elevation;
            if(detail)
            {
                // NASA SVS unsigned height units are 0.5 m. The constant 10 km offset
                // cancels in central differences. Account for converging meridians.
                float2 stepUV=_Lola_TexelSize.xy;
                float2 dh=float2(relief(uv+float2(stepUV.x,0))-relief(uv-float2(stepUV.x,0)),
                                relief(uv+float2(0,stepUV.y))-relief(uv-float2(0,stepUV.y)));
                float2 slope=dh*32767.5/(2*1737400.*stepUV*float2(6.2831853,3.14159265));
                slope.x/=max(.10,length(float2(xy.x,z)));
                float3 east=normalize(cross(n,north)+right*.0001);
                float3 localNorth=cross(east,n);
                float3 terrain=normalize(n-1.32*(east*slope.x+localNorth*slope.y));
                sunlit=dot(terrain,_Sun.xyz)*smoothstep(-.09,.045,elevation);
            }
            float incidence=saturate(sunlit);
            float lunarDay=incidence/(incidence+z+.016);
            half3 rock=SAMPLE_TEXTURE2D(_Lroc,sampler_Lroc,uv).rgb;
            // Modest earthshine preserves the unlit limb against the black sky.
            half3 light=half3(.016,.023,.033)+half3(1.64,1.67,1.73)*(lunarDay+.16*incidence);
            return half4(rock*light*coverage,coverage);
        }
        ENDHLSL

        Pass
        {
            Name "FarField"
            ZWrite Off ZTest LEqual Cull Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            struct Input
            {
                float3 corner:POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Data
            {
                float4 pos:SV_POSITION;
                float3 uv:TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Data vert(Input i)
            {
                Data o=(Data)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float id=i.corner.z;
                float3 center=id<.5?_Moon.xyz:id<1.5?_Sun.xyz:_Escort.xyz;
                float3 x=normalize(cross(float3(0,1,0),center));
                float3 y=cross(center,x);
                float2 uv=i.corner.xy*(id<.5?1.30:id<1.5?16.0:1.0);
                float tangent=id<.5?.00457:id<1.5?.00465:.0052;
                float3 ray=center+tangent*(x*uv.x+y*uv.y);
                // Remote discs have no artificial 400-m IPD parallax. Ordinary depth testing
                // still hides them behind the Earth, station structure, gloves and hatches.
                o.pos=TransformWorldToHClip(GetCameraPositionWS()+ray*(_ProjectionParams.z*.89));
                o.uv=float3(uv,id);
                return o;
            }
            half4 frag(Data i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p=i.uv.xy;
                float r=length(p);
                float pixel=max(.0002,fwidth(r));
                if(i.uv.z<.5) return lunar(p,pixel, pixel<.10);
                if(i.uv.z<1.5)
                {
                    float disc=1-smoothstep(1-.55*pixel,1+.55*pixel,r);
                    float limb=.50+.50*sqrt(saturate(1-r*r));
                    float aureole=.16*exp2(-2.7*max(0,r-1))+.014*exp2(-.62*r);
                    aureole*=1-smoothstep(5.5,7.9,r);
                    // Local veiling glare suppresses stars immediately around the optical image.
                    float veil=(1.-smoothstep(3.,15.9,r))*.95;
                    return half4(half3(1,.908,.75)*aureole+disc*limb*half3(1.66,1.46,1.18),max(veil,disc));
                }
                // A remote service satellite with two narrow reflective panels and an anti-collision light.
                p=mul(float2x2(.946,.324,-.324,.946),p);
                float2 q=abs(p);
                float aa=clamp(pixel,.001,.38);
                float bus=1-smoothstep(-aa*.5,aa*.5,max(q.x-.117,q.y-.138));
                float panel=1-smoothstep(-aa*.5,aa*.5,max(abs(q.x-.37)-.229,q.y-.067));
                float shaft=1-smoothstep(-aa*.5,aa*.5,max(q.x-.16,q.y-.012));
                float fine=1-smoothstep(.016,.12,aa);
                float gridLine=max(step(.059,q.y),step(.91,frac((q.x-.137)*8.65)));
                float foil=smoothstep(.09,.108,q.x)+smoothstep(.108,.124,q.y);
                half3 cells=lerp(half3(.109,.178,.29),half3(.28,.34,.41),gridLine*fine);
                cells*=1.-fine*(.38*step(.014,p.y)+.15*step(-.018,p.y));
                half3 metal=lerp(half3(.51,.51,.46),half3(.29,.19,.078),saturate(foil)*fine);
                metal*=1.-fine*(.5*step(p.y,-.053)+.23*step(p.x,-.054));
                float flash=_Escort.w*exp2(-24*dot(p-float2(.025,.119),p-float2(.025,.119)));
                half3 colour=cells*panel+half3(.27,.26,.24)*shaft*(1.-panel);
                colour=colour*(1.-bus)+metal*bus+half3(.79,.39,.122)*flash;
                return half4(colour,saturate(max(bus,max(shaft,panel))+flash));
            }
            ENDHLSL
        }

        // Single 2D optical plate cached once, off the XR eye targets. No second live camera.
        Pass
        {
            Name "LunarPlate"
            Tags {"LightMode"="LunarPlate"}
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex plateVert
            #pragma fragment plateFrag
            struct PlateData {float4 pos:SV_POSITION; float2 uv:TEXCOORD0;};
            PlateData plateVert(uint vertexID:SV_VertexID)
            {
                PlateData o;
                o.pos=GetFullScreenTriangleVertexPosition(vertexID);
                o.uv=GetFullScreenTriangleTexCoord(vertexID);
                return o;
            }
            half4 plateFrag(PlateData i):SV_Target
            {
                float2 p=(i.uv-.5)*2.12;
                half4 m=lunar(p,.012,true);
                return half4(m.rgb+half3(.001,.002,.003)*(1-m.a),1);
            }
            ENDHLSL
        }
    }
}
