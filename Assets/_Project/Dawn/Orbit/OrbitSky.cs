using UnityEngine;
using UnityEngine.Rendering;
using StarPatrol.UI;
using SpaceStationVR.EVA;

namespace SpaceStationVR.Dawn
{
    // Local celestial frame for the teaching orbit. Directions are from the station to the body.
    public sealed class OrbitSky : MonoBehaviour
    {
        public static readonly Vector3 Sun=new Vector3(.52f,.455f,-.714f).normalized;
        public static readonly Vector3 Moon=new Vector3(-.31f,.309f,-.91f).normalized;
        public Vector3 Escort { get; private set; }
        public bool PolarTrack => track==1;
        public bool Ready => discs && relief && reflectance && mesh;
        public bool ExteriorKeyAligned => key && Vector3.Dot(-key.transform.forward,Sun)>.99999f;
        StationMissionManager mission;
        EVAAirlockSequence airlock;
        Material horizon,discs;
        internal Material HatchView {get;set;}
        Texture2D reflectance,relief;
        RenderTexture plate;
        Light key;
        Quaternion cabinKey;
        Mesh mesh;
        bool wasOutside;
        int track=-1;
        float time;
        static readonly int Companion=Shader.PropertyToID("_Escort");

        public void Install(StationMissionManager manager,Material earth)
        {
            mission=manager;
            horizon=earth;
            airlock=FindObjectOfType<EVAAirlockSequence>(true);
            key=RenderSettings.sun;
            if(key) cabinKey=key.transform.rotation;
            horizon.SetVector("_Sun",Sun);
            var shader=Resources.Load<Shader>("Orbit/OrbitDiscs");
            reflectance=Resources.Load<Texture2D>("Orbit/lroc_color_2k");
            relief=Resources.Load<Texture2D>("Orbit/ldem_4_uint");
            if(!shader || !shader.isSupported || !reflectance || !relief)
            {
                Debug.LogError("[Orbit] Missing lunar survey data or unsupported celestial shader");
                enabled=false;
                return;
            }
            discs=new Material(shader){name="Orbit · LRO / solar disc / service companion"};
            discs.SetTexture("_Lroc",reflectance);
            discs.SetTexture("_Lola",relief);
            discs.SetVector("_Sun",Sun);
            discs.SetVector("_Moon",Moon);
            var vertices=new Vector3[12];
            var tris=new int[18];
            for(int body=0;body<3;body++)
            {
                int a=body*4,b=body*6;
                vertices[a]=new Vector3(-1,-1,body);
                vertices[a+1]=new Vector3(-1,1,body);
                vertices[a+2]=new Vector3(1,1,body);
                vertices[a+3]=new Vector3(1,-1,body);
                tris[b]=a; tris[b+1]=a+1; tris[b+2]=a+2;
                tris[b+3]=a; tris[b+4]=a+2; tris[b+5]=a+3;
            }
            mesh=new Mesh{name="Orbit · three angular quads",vertices=vertices,triangles=tris};
            mesh.bounds=new Bounds(Vector3.zero,Vector3.one*1000);
            mesh.UploadMeshData(true);
            var sky=new GameObject("Orbit_FarField",typeof(MeshFilter),typeof(MeshRenderer));
            sky.transform.SetParent(transform,false);
            sky.GetComponent<MeshFilter>().sharedMesh=mesh;
            var draw=sky.GetComponent<MeshRenderer>();
            draw.shadowCastingMode=ShadowCastingMode.Off;
            draw.lightProbeUsage=LightProbeUsage.Off;
            draw.reflectionProbeUsage=ReflectionProbeUsage.Off;
            draw.allowOcclusionWhenDynamic=false;
            draw.receiveShadows=false;
            draw.sharedMaterial=discs;
            mission.OnMissionResetEvent.AddListener(ResetClock);
            ResetClock();
        }

        void ResetClock()
        {
            time=0;
            track=-1;
            if(wasOutside && key) key.transform.rotation=cabinKey;
            wasOutside=false;
        }

        void LateUpdate()
        {
            if(!discs || !mission) return;
            if(track!=mission.Shift.Variant)
            {
                track=mission.Shift.Variant;
                // The second shift is a polar observation pass. The other two use the 1216 ground track.
                float tilt=(PolarTrack?78f:26f)*Mathf.Deg2Rad;
                horizon.SetVector("_Pole",new Vector3(0,Mathf.Sin(tilt),-Mathf.Cos(tilt)));
                horizon.SetFloat("_Polar",PolarTrack?1:0);
                horizon.SetFloat("_Longitude",PolarTrack?.43f:.835f);
                if(HatchView)
                {
                    HatchView.SetVector("_Pole",horizon.GetVector("_Pole"));
                    HatchView.SetFloat("_Polar",horizon.GetFloat("_Polar"));
                    HatchView.SetFloat("_Longitude",horizon.GetFloat("_Longitude"));
                }
            }
            bool outside=airlock && airlock.IsOutside;
            if(wasOutside!=outside)
            {
                if(key) key.transform.rotation=outside?Quaternion.LookRotation(-Sun,Vector3.up):cabinKey;
                wasOutside=outside;
            }
            if(!mission.IsMissionRunning || mission.IsMissionComplete || Time.deltaTime<=0) return;
            time+=Time.deltaTime;
            float orbit=time*.0048f;
            Escort=new Vector3(.43f*Mathf.Sin(orbit-.83f),.352f+.047f*Mathf.Cos(orbit),-1).normalized;
            float blink=Mathf.Repeat(time,3.8f);
            float light=Mathf.Clamp01(1-Mathf.Abs(blink-.24f)*4.7f);
            discs.SetVector(Companion,new Vector4(Escort.x,Escort.y,Escort.z,light*light));
        }

        public Texture LunarPlate()
        {
            if(!Ready) return null;
            if(plate && plate.IsCreated()) return plate;
            if(!plate) plate=new RenderTexture(256,256,0,RenderTextureFormat.ARGB32)
                {name="LRO · optical plate",wrapMode=TextureWrapMode.Clamp};
            plate.Create();
            var command=CommandBufferPool.Get("LRO optical plate");
            try
            {
                command.SetRenderTarget(plate);
                command.DrawProcedural(Matrix4x4.identity,discs,1,MeshTopology.Triangles,3);
                Graphics.ExecuteCommandBuffer(command);
            }
            finally { CommandBufferPool.Release(command); }
            return plate;
        }

        void OnDestroy()
        {
            if(mission) mission.OnMissionResetEvent.RemoveListener(ResetClock);
            if(wasOutside && key) key.transform.rotation=cabinKey;
            if(plate){plate.Release();Destroy(plate);}
            if(mesh) Destroy(mesh);
            if(discs) Destroy(discs);
        }
    }
}
