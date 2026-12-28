using System.Collections;
using StarPatrol.UI;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Dawn
{
    [DefaultExecutionOrder(1014)]
    public sealed class OrbitObservatory : MonoBehaviour
    {
        StationMissionManager mission;
        StationOps.StationView garden;
        Transform needle,growLights,plants,hinge;
        readonly Transform[] covers=new Transform[8];
        float stow;
        Light lamp, bounce;
        public Transform Plants => plants;
        public bool Open => stow>.97f;

        public void Install(StationOps ops,StationMissionManager manager)
        {
            if (!FlightHardware.Prepare("LifeScience")) {enabled=false;return;}
            mission=manager;
            garden=ops.Find("BioLab");
            foreach(var st in ops.Stations) AttachCartridge(st);
            var lab=FlightHardware.Group("Lab",transform,new Vector3(0,0,-6.7f),Quaternion.Euler(0,180,0));
            FlightHardware.Part("LabDesk",lab,Vector3.zero);
            FlightHardware.Part("GrowthChamber",lab,Vector3.zero);
            FlightHardware.Part("LabBoard",lab,Vector3.zero);
            needle=FlightHardware.Part("Index",lab,new Vector3(.284f,-.461f,-.196f));
            growLights=FlightHardware.Part("GrowLights",lab,Vector3.zero);
            // A rigid hinge behind the three keys lets the instrument fold back for photography.
            var display=garden.console.transform;
            hinge=FlightHardware.Group("MonitorHinge",lab,new Vector3(-.353f,-.321f,-6.771f),display.rotation);
            display.SetParent(hinge,true);
            GetComponent<OrbitHardware>().InstallButton(garden,lab,new Vector3(.56f,-.462f,-.202f));
            foreach(var r in garden.root.GetComponentsInChildren<MeshRenderer>(true))
                if (!r.name.Contains("FrontGrabRail") && !r.name.Contains("Socket_Status")
                    && !r.name.Contains("IncubatorGlassSide")) r.enabled=false;
            var probe=garden.extra;
            probe.pivot.parent.position=new Vector3(.45f,-.432f,-6.404f);
            probe.pivot.GetComponent<MeshRenderer>().enabled=false;
            var knob=FlightHardware.Part("Probe",probe.pivot.parent,Vector3.zero,false);
            knob.SetParent(probe.pivot,true);
            probe.lamp.transform.localPosition=new Vector3(.045f,.045f,-.03f);
            probe.lamp.transform.localScale=Vector3.one*.012f;
            foreach(var r in FindObjectsOfType<MeshRenderer>())
            {
                string n=r.name;
                if (n=="S5_Cupola_Sill" || n=="S5_Cupola_GlassSmudges" || n=="Cabinet_LabManifold" || n=="Cabinet_ServiceLoop_00" || n=="Cabinet_ServiceLoop_01"
                    || n=="Cabinet_ServiceLoop_02" || n.StartsWith("CrewTablet_")
                    || n.StartsWith("Window_Shutter_") || n.StartsWith("Window_Frame_") || n=="Window_AmbientRing"
                    || n=="BioLab_Label_CrispTMP") r.enabled=false;
            }
            var port=FlightHardware.Group("Aperture",transform,new Vector3(0,.25f,-8.02f),lab.rotation);
            FlightHardware.Part("PortRing",port,Vector3.zero);
            for(int i=0;i<8;i++)
                covers[i]=FlightHardware.Part("Slat"+(i<4?i:i==4?2:i-4),port,Vector3.zero);
            var light=GameObject.Find("Point Light_Grow");
            if(light) lamp=light.GetComponent<Light>();
            var fill=GameObject.Find("Accent_Cupola_EarthBounce");
            if(fill) bounce=fill.GetComponent<Light>();
            StageEarth();
            mission.OnMissionResetEvent.AddListener(ResetHinge);
            ResetHinge();
        }

        void OnDestroy()
        {
            if(mission) mission.OnMissionResetEvent.RemoveListener(ResetHinge);
            if(orbit) Destroy(orbit);
            if(zenith) Destroy(zenith);
        }

        void ResetHinge()
        {
            stow=0;
            hinge.localRotation=Quaternion.identity;
        }

        void AttachCartridge(StationOps.StationView st)
        {
            if(!st.prop) return;
            FlightHardware.Hide(st.prop);
            var socket=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
            var holder=new GameObject("Orbit_ServiceUnit").transform;
            holder.SetParent(st.prop,false);
            holder.localRotation=Quaternion.Inverse(socket.rotation)*RackHeading(st.index);
            FlightHardware.Part(st.index==0?"CellPack":st.index==1?"AirCartridge":"RootCassette",holder,Vector3.zero);
            if(st.index==2)
                plants=FlightHardware.Part("LeafCanopy",holder,new Vector3(0,.046f,0));
            if (st.prop.TryGetComponent<BoxCollider>(out var box))
            {
                box.center=st.index==2?new Vector3(0,0,.054f):Vector3.zero;
                box.size=st.index==0?new Vector3(.364f,.308f,.306f):
                    st.index==1?new Vector3(.296f,.256f,.255f):new Vector3(.307f,.265f,.279f);
            }
        }

        static Quaternion RackHeading(int index) => Quaternion.Euler(0,index==0?90:index==1?-90:180,0);

        // A desktop hand is synthetic. Preserve real grip rotation and reversal checks for tracked hands.
        public static Quaternion PresentRotation(StationOps.StationView st)
        {
            var socket=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
            return Quaternion.Inverse(RackHeading(st.index))*socket.rotation;
        }

        void LateUpdate()
        {
            if (!mission) return;
            float cover=0;
            if (mission.shutters.Length!=0 && mission.shutters[0].board)
            {
                var shutter=mission.shutters[0];
                float original=shutter.initialLocalScale[shutter.collapseAxis];
                if(Mathf.Abs(original)>.0001f)
                    cover=Mathf.InverseLerp(1f,mission.shutterClosedHeightRatio,shutter.board.localScale[shutter.collapseAxis]/original);
            }
            for(int i=0;i<8;i++)
            {
                int j=i%4;
                float height=.17f+.34f*j;
                float end=1.57f+j*.015f;
                float offset=Mathf.Min(end, height+cover*1.4f);
                covers[i].localPosition=new Vector3(0,i<4?offset:-offset,-.038f+j*.036f);
                bool show=offset<1.52f && !mission.WindowFullyOpen;
                if(show!=covers[i].gameObject.activeSelf) covers[i].gameObject.SetActive(show);
            }
            bool fold=mission.IsWindowOpening || mission.WindowOpenedThisRun;
            stow=Mathf.MoveTowards(stow,fold?1:0,Time.deltaTime*.76f);
            hinge.localRotation=Quaternion.Euler(Mathf.SmoothStep(0,72,stow),0,0);
            bool growing=(garden.completed || (garden.standby && mission.IsPowerFixed)) && mission.Shift.Has(OrbitShift.Grow);
            if (growLights.gameObject.activeSelf!=growing) growLights.gameObject.SetActive(growing);
            if (lamp)
            {
                if (lamp.enabled!=growing) lamp.enabled=growing;
                lamp.color=new Color(1f,.91f,.806f);
                lamp.intensity=growing?(garden.completed?.36f:.18f):0;
            }
            if (bounce)
            {
                bounce.color=new Color(.65f,.81f,1f);
                bounce.intensity=Mathf.Lerp(.16f,.43f,cover)*mission.AccentPower(bounce.transform.position.z);
            }
            float water=garden.standby ? mission.Shift.Moisture : 0;
            needle.localRotation=Quaternion.Euler(0,0,-145f-2.6f*water)*Quaternion.Euler(0,180,0);
            float vigor=garden.standby ? Mathf.InverseLerp(15,mission.Shift.Low,water) : .4f;
            // Small change in turgor only. Germination is not instantaneous.
            plants.localScale=Vector3.MoveTowards(plants.localScale,new Vector3(1,.84f+vigor*.16f,1),.12f*Time.deltaTime);
        }

        Material orbit,zenith;
        public bool HasHorizon => orbit;
        void StageEarth()
        {
            var shader=Resources.Load<Shader>("Orbit/OrbitalHorizon");
            if(!shader || !shader.isSupported) return;
            orbit=new Material(shader) { name="Orbit · Himalayan sunrise" };
            orbit.SetTexture("_Day",Resources.Load<Texture2D>("Orbit/Atlas_daymap"));
            orbit.SetTexture("_Clouds",Resources.Load<Texture2D>("Orbit/Atlas_clouds"));
            orbit.SetTexture("_Cities",Resources.Load<Texture2D>("Orbit/Atlas_nightmap"));
            orbit.SetTexture("_Fine",Resources.Load<Texture2D>("Orbit/Grain"));
            gameObject.AddComponent<OrbitSky>().Install(mission,orbit);
            const float scale=2.5f;
            orbit.SetFloat("_Radius",150f*scale);
            var lockRoom=GetComponent<OrbitAirlock>();
            if(lockRoom && lockRoom.Aperture)
            {
                zenith=new Material(orbit){name="Orbit · zenith limb"};
                zenith.SetFloat("_ZenithView",1);
                GetComponent<OrbitSky>().HatchView=zenith;
                lockRoom.Aperture.sharedMaterial=zenith;
            }
            foreach(var r in FindObjectsOfType<MeshRenderer>(true))
            {
                if (r.name.StartsWith("Window_Cupola_") || r.name=="Window_Glass_Pane") r.enabled=false;
                if (r.name=="Exterior_Earth_Atmosphere") r.enabled=false;
                if(r.name!="Exterior_Earth") continue;
                var earth=r.transform;
                var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                float w=mesh.bounds.size.y*earth.lossyScale.y;
                earth.localScale*=308.6f*scale/Mathf.Max(Mathf.Abs(w),.01f);
                earth.position=new Vector3(0,-135.7f*scale,-6f-84.8f*scale);
                r.sharedMaterial=orbit;
                r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows=false;
                var rot=earth.GetComponent<SpaceStationVR.MemberD.EarthRotator>();
                if(rot) rot.enabled=false;
            }
        }
    }
}
