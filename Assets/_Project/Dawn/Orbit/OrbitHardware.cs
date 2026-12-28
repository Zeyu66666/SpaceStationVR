using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarPatrol.UI;
using SpaceStationVR.Integration;

namespace SpaceStationVR.Dawn
{
    /// <summary>Runtime installation of the scale Blender parts. The scene's XRI objects remain authoritative.</summary>
    internal static class FlightHardware
    {
        static Material paint, crewPaint, uniformPaint, railPaint, cabinetPaint;
        static readonly HashSet<string> crewParts=new HashSet<string>();
        static readonly Dictionary<string,Mesh> meshes=new Dictionary<string,Mesh>();
        public static bool Lite { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            paint=crewPaint=uniformPaint=railPaint=cabinetPaint=null;
            crewParts.Clear();
            meshes.Clear();
            Lite=Application.isMobilePlatform || Array.IndexOf(Environment.GetCommandLineArgs(),"-orbitLite")>=0;
        }

        public static bool Prepare(string kit)
        {
            if (!paint)
            {
                var shader=Resources.Load<Shader>("Orbit/FlightFinish");
                if (!shader || !shader.isSupported) { Debug.LogError("[Orbit] FlightFinish shader unavailable"); return false; }
                paint=new Material(shader){name="Orbit · flight finish",enableInstancing=true};
                paint.SetTexture("_BaseMap",Resources.Load<Texture2D>("Orbit/Plates"));
                paint.SetTexture("_Grain",Resources.Load<Texture2D>("Orbit/Grain"));
            }
            if(kit=="Handholds" && !railPaint)
            {
                var indices=Resources.Load<Texture2D>("Orbit/RailMarks");
                if(!indices) { Debug.LogError("[Orbit] Missing rail number atlas"); return false; }
                railPaint=new Material(paint){name="Orbit · EVA rail numbers"};
                railPaint.SetTexture("_BaseMap",indices);
            }
            if(kit=="Crew" && !uniformPaint)
            {
                uniformPaint=new Material(paint){name="Orbit · woven shell"};
                if(uniformPaint.HasProperty("_Fabric")) uniformPaint.SetFloat("_Fabric",1f);
            }
            var asset=Resources.Load<GameObject>("Orbit/"+kit+(Lite?"Lite":""));
            if (!asset) { Debug.LogError("[Orbit] kit missing "+kit); return false; }
            bool crew=kit=="Quarters" || kit=="Passage" || kit=="Truss";
            if(crew && !crewPaint)
            {
                crewPaint=new Material(paint){name="Orbit · crew equipment"};
                crewPaint.SetTexture("_BaseMap",Resources.Load<Texture2D>("Orbit/CrewPlates"));
            }
            foreach(var mf in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.sharedMesh) continue;
                meshes[mf.name]=mf.sharedMesh;
                if(crew) crewParts.Add(mf.name);
            }
            return true;
        }

        public static Transform Group(string name,Transform parent,Vector3 world,Quaternion rot)
        {
            var t=new GameObject("Orbit_"+name).transform;
            t.SetParent(parent,false);
            t.SetPositionAndRotation(world,rot);
            return t;
        }

        public static Mesh MeshFor(string id)=>meshes.TryGetValue(id,out var mesh)?mesh:null;

        public static Transform Part(string name,Transform parent,Vector3 local,bool flip=true)
        {
            if (!meshes.TryGetValue(name,out var mesh)) { Debug.LogError("[Orbit] missing part "+name); return null; }
            var go=new GameObject("Orbit_"+name,typeof(MeshFilter),typeof(MeshRenderer));
            var t=go.transform;
            t.SetParent(parent,false);
            t.localPosition=local;
            if (flip) t.localRotation=Quaternion.Euler(0,180,0);
            go.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.GetComponent<MeshRenderer>();
            bool clothing = uniformPaint && (name.StartsWith("Cabin",StringComparison.Ordinal) ||
                name.StartsWith("EVA",StringComparison.Ordinal)) && parent.name.EndsWith(" clothing",StringComparison.Ordinal);
            renderer.sharedMaterial=name.StartsWith("Hold",StringComparison.Ordinal) && railPaint ? railPaint :
                clothing?uniformPaint:crewParts.Contains(name)?crewPaint:paint;
            if(name.StartsWith("OverheadBin",StringComparison.Ordinal) || name=="CabinDoor" || name=="CrewBunk" || name=="MessRack" ||
               name=="CrewBadge" || name=="Sanitation" || name=="ReturnStrip")
            {
                if(!cabinetPaint)
                {
                    cabinetPaint=new Material(crewPaint){name="Orbit · cabin enamel"};
                    cabinetPaint.SetFloat("_CabinEnamel",1);
                }
                renderer.sharedMaterial=cabinetPaint;
            }
            renderer.shadowCastingMode=Lite ? ShadowCastingMode.Off : ShadowCastingMode.On;
            return t;
        }

        public static void Hide(Transform root)
        {
            if (!root) return;
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true)) r.enabled=false;
        }
    }

    [DefaultExecutionOrder(1012)]
    public sealed class OrbitHardware : MonoBehaviour
    {
        StationOps.StationView power,air;
        StationMissionManager mission;
        Transform volts,amps,litres;
        readonly Transform[] rockers=new Transform[4];
        readonly Renderer[] lenses=new Renderer[4];
        readonly bool[] contact=new bool[4];
        MaterialPropertyBlock indicator;
        public bool Contact(int index)=>contact[index];
        public float RockerAngle(int i)=>Mathf.DeltaAngle(0,rockers[i].localEulerAngles.x);
        readonly Transform[] caps=new Transform[3];
        readonly Vector3[] homes=new Vector3[3];
        readonly float[] push={-1,-1,-1};

        public void Install(StationOps ops, StationMissionManager owner)
        {
            if (!FlightHardware.Prepare("Service")) { enabled=false; return; }
            mission=owner;
            power=ops.Find("Power");
            air=ops.Find("LifeSupport");
            if(power==null || air==null) { enabled=false; return; }
            Rack(power,false);
            Rack(air,true);
            // The battery is undervoltage. The gauge and the amber light convey that state.
            // Keep the existing mission events but prevent the old long sparks crossing the hands.
            var sparks=GameObject.Find("VFX_PowerSparks");
            if(sparks && sparks.TryGetComponent<ParticleSystemRenderer>(out var particles)) particles.enabled=false;
            var bubbles=GameObject.Find("VFX_OxygenBubbles");
            if(bubbles && bubbles.TryGetComponent<ParticleSystemRenderer>(out var bubblesFx)) bubblesFx.enabled=false;
            var flight=FlightHardware.Group("Flight",transform,new Vector3(-1.601f,-.026f,.35f),Quaternion.LookRotation(Vector3.left));
            FlightHardware.Part("FlightCabinet",flight,Vector3.zero);
            var walls=GameObject.Find("Cabin_BoundaryColliders");
            if(walls)
            {
                // Screen bezels and the switch pivot project past the original collision planes.
                OrbitAirlock.Barrier(walls.transform,"Power face",new Vector3(1.35f,.213f,.35f),new Vector3(.204f,.67f,1.53f),Quaternion.identity);
                OrbitAirlock.Barrier(walls.transform,"Power hinge",new Vector3(1.334f,-.19f,1.02f),new Vector3(.17f,.41f,.19f),Quaternion.identity);
                OrbitAirlock.Barrier(walls.transform,"Air face",new Vector3(-1.356f,.213f,-2.35f),new Vector3(.207f,.67f,1.53f),Quaternion.identity);
            }
            foreach(var prop in FindObjectsOfType<StationAmbientZeroGProp>())
            {
                switch(prop.name)
                {
                    case "Ambient_WaterDrop_CoreMain":
                    case "Ambient_WaterDrop_CoreSub":
                    case "Ambient_AerospacePen_Core":
                    case "Ambient_FloatingCitrus_Hab":
                    case "Ambient_Wrench_Power":
                        prop.gameObject.SetActive(false);
                        break;
                    case "Ambient_DrinkPouch_Core": prop.MovePocket(new Vector3(1.14f,-.28f,-3.06f)); break;
                    case "Ambient_OrbitalCamera_Cupola": prop.MovePocket(new Vector3(1.26f,.45f,-6.05f)); break;
                    case "Ambient_WaterDrop_CupolaLarge": prop.MovePocket(new Vector3(-1.19f,.45f,-5.9f)); break;
                    case "Ambient_WaterDrop_CupolaSmall": prop.MovePocket(new Vector3(-1.27f,.57f,-6.1f)); break;
                }
            }
        }

        void Rack(StationOps.StationView st,bool life)
        {
            var root=FlightHardware.Group(st.id+"Frame",transform,
                new Vector3(life?-1.44f:1.44f,0,life?-2.35f:.35f),Quaternion.Euler(0,life?-90:90,0));
            FlightHardware.Part(life?"AirShell":"PowerShell",root,Vector3.zero);
            FlightHardware.Part(life?"AirFace":"PowerFace",root,Vector3.zero);
            foreach(var r in st.root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.name.StartsWith(st.id+"_") || r.name.Contains("Status") || r.name.EndsWith("GlowRing")
                    || r.name.Contains("Umbilical")) continue;
                r.enabled=false;
            }
            var pos=life?new Vector3(-.225f,-.53f,-.043f):new Vector3(.38f,-.517f,-.043f);
            InstallButton(st,root,pos);
            if(life)
            {
                litres=FlightHardware.Part("Index",root,new Vector3(-.239f,-.254f,-.032f));
                FlightHardware.Hide(st.extra.pivot);
                FlightHardware.Part("CamLock",st.extra.pivot,new Vector3(0,0,-.10f),false);
                var lever=st.extra.interactable.transform.parent;
                FlightHardware.Hide(lever);
                FlightHardware.Part("LockTab",lever,new Vector3(0,-.03f,.04f),false);
                if(st.extra.flowFloat)
                {
                    var flow=st.extra.flowFloat.transform.parent;
                    FlightHardware.Hide(flow);
                    flow.position=root.TransformPoint(-.028f,-.42f,-.018f);
                    st.extra.flowFloat.enabled=true;
                    st.extra.flowFloat.transform.localScale=new Vector3(.028f,.017f,.012f);
                }
            }
            else
            {
                indicator=new MaterialPropertyBlock();
                indicator.SetFloat("_LampSupply",.008f);
                for(int i=0;i<rockers.Length;i++)
                {
                    var pivot=new GameObject("Contactor_"+i).transform;
                    pivot.SetParent(root,false);
                    pivot.localPosition=new Vector3(-.551f+i*.108f,.084f,-.042f);
                    lenses[i]=FlightHardware.Part("PowerRocker",pivot,Vector3.zero).GetComponent<Renderer>();
                    lenses[i].SetPropertyBlock(indicator);
                    pivot.localRotation=Quaternion.Euler(-19f,0,0);
                    rockers[i]=pivot;
                }
                volts=FlightHardware.Part("Index",root,new Vector3(.176f,-.242f,-.032f));
                amps=FlightHardware.Part("Index",root,new Vector3(.407f,-.242f,-.032f));
                var arm=st.extra.pivot;
                FlightHardware.Hide(arm.parent);
                FlightHardware.Part("Breaker",arm,Vector3.zero,false);
            }
        }

        public Transform IgnitionCap(int stationIndex) =>
            stationIndex>=0 && stationIndex<caps.Length ? caps[stationIndex] : null;

        internal void InstallButton(StationOps.StationView st, Transform holder, Vector3 pos)
        {
            int index=st.index;
            caps[index]=FlightHardware.Part("Ignition",holder,pos);
            homes[index]=pos;
            st.restart.transform.position=holder.TransformPoint(pos+Vector3.back*.014f);
            st.restart.activated.AddListener(_=>push[index]=Time.time);
        }

        static void Drive(Transform needle,float value)
        {
            if (!needle) return;
            var angle=145f+260f*Mathf.Clamp01(value);
            // Artwork uses clockwise angles, the model faces the viewer.
            var wanted=Quaternion.Euler(0,0,-angle)*Quaternion.Euler(0,180,0);
            needle.localRotation=Quaternion.Slerp(needle.localRotation,wanted,1f-Mathf.Exp(-12f*Time.deltaTime));
        }

        void LateUpdate()
        {
            if(!mission) return;
            var shift=mission.Shift;
            for(int k=0;k<rockers.Length;k++)
            {
                float travel=k==3?(power.completed?1f:power.extra.travel):
                    (power.standby && shift.Has(1<<k)?1f:0f);
                bool closed=k==3?power.completed:travel>.99f;
                if(contact[k]!=closed)
                {
                    contact[k]=closed;
                    lenses[k].SetPropertyBlock(closed?null:indicator);
                    if(k<3 && power.standby) DawnAudio.PlayAt("tick",rockers[k].position,.12f,1f+k*.04f);
                }
                var target=Quaternion.Euler(Mathf.Lerp(-19f,19f,travel),0,0);
                // The main rocker is keyed to the breaker shaft. A second follower
                // would lag the handle on fast drags and on spring return.
                rockers[k].localRotation=k==3?target:
                    Quaternion.RotateTowards(rockers[k].localRotation,target,Time.deltaTime*350f);
            }
            float v=power.completed ? 28.4f : power.standby ? 28.1f : 18.6f;
            Drive(volts,v/30f);
            Drive(amps,power.standby?shift.Consumption/v/5f:0);
            float airBalance = 1f - Mathf.Clamp01(Mathf.Abs(shift.AirLeft - shift.Demand) / 5f);
            float airNeedle = air.completed ? .36f :
                shift.Testing ? .10f + .26f * shift.FlowProgress * (.45f + .55f * airBalance) :
                air.standby ? .08f + .26f * airBalance : .08f;
            Drive(litres, airNeedle);
            for(int i=0;i<caps.Length;i++)
            {
                if (!caps[i]) continue;
                float t=Mathf.Clamp01((Time.time-push[i])/.22f);
                caps[i].localPosition=homes[i]+Vector3.forward*(.014f*Mathf.Sin(t*Mathf.PI));
            }
        }
    }
}
