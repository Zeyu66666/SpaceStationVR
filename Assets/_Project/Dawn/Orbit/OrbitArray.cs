using StarPatrol.UI;
using SpaceStationVR.EVA;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // A one-axis, no-loss projection experiment. Power is a scaled teaching value.
    public sealed class OrbitArray : MonoBehaviour
    {
        StationMissionManager mission;
        EVAStage4Controller controls;
        OrbitShift shift;
        Transform panel;
        readonly Transform[] shafts=new Transform[2], keys=new Transform[4];
        readonly Image[] tops=new Image[4];
        readonly Image[] icons=new Image[4];
        readonly TMP_Text[] captions=new TMP_Text[4];
        readonly float[] tapped={-1,-1,-1,-1};
        Material glass;
        Mesh laminate;
        TMP_Text current, margin, budget, state, angle;
        RectTransform bar, limit, wafer;
        Image fill;
        float physical;
        int version=-1;
        int lastDegrees=int.MinValue,lastStatus=-1,lastWatts=-1;
        // The spars are on a common, inclined trunnion. Project the original boom axis
        // into the plane perpendicular to sunlight so zero incidence is attainable.
        static readonly Vector3 Axis=Vector3.ProjectOnPlane(Vector3.right,OrbitSky.Sun).normalized;
        static readonly Quaternion Square=Quaternion.LookRotation(OrbitSky.Sun,Vector3.Cross(OrbitSky.Sun,Axis));
        public const float Scale=.54f;
        public static Vector3 PanelSize => new Vector3(.973f,.623f,.15f)*Scale;
        public Vector3 Normal(int index) => shafts[index] ? shafts[index].forward : Vector3.zero;
        public Transform Shaft(int index) => shafts[index];
        public float Output => OrbitShift.SolarRating*Mathf.Clamp01(Vector3.Dot(Normal(0),OrbitSky.Sun));
        public int Reading => Mathf.RoundToInt(Output);
        public bool MeetsLoad => Settled && Reading>=shift.MinimumSolarWatts && shift.Tracking;
        public TMP_Text Status => state;
        public bool Settled => shift!=null && Mathf.Abs(physical-shift.SolarAngle)<.001f;
        public float WingAngle => physical;

        public void Install(EVAStage4Controller owner,StationMissionManager manager,Transform board,Transform hub)
        {
            controls=owner;
            mission=manager;
            shift=manager.Shift;
            panel=board;
            if(FlightHardware.Prepare("Expedition"))
            {
                FlightHardware.Part("ArrayBoard",panel,Vector3.zero,false).localScale=Vector3.one*Scale;
                BuildWing(0,hub.parent);
                foreach(var root in FindObjectsOfType<Transform>(true))
                {
                    if(root.name!="Ext_SolarWing_Starboard") continue;
                    BuildWing(1,root);
                    break;
                }
            }
            if(!shafts[0] || !shafts[1]) {Debug.LogError("[Orbit] Missing solar drive or PV material");enabled=false;return;}
            BuildMeter();
            Snap();
            mission.OnMissionResetEvent.AddListener(Snap);
        }

        void Snap()
        {
            physical=shift.SolarAngle;
            version=-1;
            for(int k=0;k<tapped.Length;k++) tapped[k]=-1;
            PoseWings();
        }

        void OnDestroy()
        {
            if(mission) mission.OnMissionResetEvent.RemoveListener(Snap);
            if(glass) Destroy(glass);
            if(laminate) Destroy(laminate);
        }

        void BuildWing(int index,Transform parent)
        {
            if(!glass)
            {
                var shader=Resources.Load<Shader>("Orbit/PvLaminate");
                if(!shader || !shader.isSupported) return;
                glass=new Material(shader){name="Orbital photovoltaic laminate",enableInstancing=true};
                glass.SetVector("_Sun",OrbitSky.Sun);
                glass.SetTexture("_Surface",Resources.Load<Texture2D>("Orbit/Grain"));
                // Each wing has a single glass draw with 24 independent UV islands.
                // Opaque backing, mast sections and the stiffeners still use the metal kit.
                const float w=.418f,h=.774f;
                var positions=new Vector3[96];
                var uv=new Vector2[96];
                var indices=new int[144];
                for(int j=0;j<24;j++)
                {
                    float x=1.645f+.93f*(j/2),y=(j%2==0?.945f:-.945f);
                    int k=j*4,n=j*6;
                    positions[k]=new Vector3(x-w,y-h,.006f);
                    positions[k+1]=new Vector3(x-w,y+h,.006f);
                    positions[k+2]=new Vector3(x+w,y+h,.006f);
                    positions[k+3]=new Vector3(x+w,y-h,.006f);
                    uv[k]=Vector2.zero; uv[k+1]=Vector2.up; uv[k+2]=Vector2.one; uv[k+3]=Vector2.right;
                    indices[n]=k;indices[n+1]=k+2;indices[n+2]=k+1;
                    indices[n+3]=k;indices[n+4]=k+3;indices[n+5]=k+2;
                }
                laminate=new Mesh {name="PV glass · 24 laminates",vertices=positions,uv=uv,triangles=indices};
                laminate.RecalculateBounds();
                laminate.UploadMeshData(true);
            }
            int side=index==0?1:-1;
            foreach(var r in parent.GetComponentsInChildren<MeshRenderer>(true))
                if(r.name.StartsWith("Solar_",System.StringComparison.Ordinal)) r.enabled=false;
            Vector3 c=new Vector3(2.18f*side,.18f,4.55f);
            Quaternion bearing=Square*(index==0?Quaternion.identity:Quaternion.Euler(0,0,180));
            var hub=FlightHardware.Group("ArrayRoot",parent,c,bearing);
            FlightHardware.Part("ArrayHub",hub,Vector3.zero,false);
            var rotor=shafts[index]=FlightHardware.Group("Gimbal",parent,c,bearing);
            for(int j=0;j<12;j++)
                FlightHardware.Part("ArrayBeam",rotor,new Vector3(1.645f+.93f*j,0,0),false);
            var cell=new GameObject("PV laminate",typeof(MeshFilter),typeof(MeshRenderer));
            cell.transform.SetParent(rotor,false);
            cell.GetComponent<MeshFilter>().sharedMesh=laminate;
            var draw=cell.GetComponent<MeshRenderer>();
            draw.sharedMaterial=glass;
            draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            draw.receiveShadows=false;
        }

        void PoseWings()
        {
            // Port is manually driven. Starboard stays sun-normal on its automatic drive.
            if(shafts[0]) shafts[0].rotation=Square*Quaternion.AngleAxis(physical,Vector3.right);
            if(shafts[1]) shafts[1].rotation=Square*Quaternion.Euler(0,0,180);
        }

        void BuildMeter()
        {
            var readout=DawnFonts.WorldCanvas(panel,panel.TransformPoint(0,.085f*Scale,.014f*Scale),
                panel.rotation*Quaternion.Euler(0,180,0),837,335);
            readout.name="Stage4_Solar_Status";
            var t=readout.transform;
            t.localScale*=Scale;
            FlightPanel.Panel(t,"Glass",0,0,837,335,FlightPanel.Face);
            FlightPanel.Panel(t,"Header",0,132,827,65,FlightPanel.Glass,2.55f);
            Text(t,"Title","太阳翼  /  追光", -238,135,310,53,39,Paper);
            budget=Text(t,"Budget","",157,135,480,52,35,Sky,TextAlignmentOptions.Right);
            current=Text(t,"Output","",-19,51,422,80,58,Paper,TextAlignmentOptions.Center);
            margin=Text(t,"Net","",267,47,240,58,40,Ice,TextAlignmentOptions.Right);
            angle=Text(t,"Angle","",-311,-5,187,56,38,Gold,TextAlignmentOptions.Center);
            // Three parallel incident rays on a rotating wafer. A flat wafer indicates normal incidence.
            for(int j=0;j<3;j++) Box(t,"Ray",-349+j*38,82,3,33,Gold);
            wafer=Rect(t,"Tracker",-311,61,84,12);
            Box(wafer,"Cell",0,0,80,10,Ice);
            Box(wafer,"Normal",0,13,3,26,Paper);
            Box(wafer,"Axis",0,0,10,10,Paper);
            Box(t,"Nominal",-4,-46,760,21,Tile);
            fill=Box(t,"Power",0,-46,760,21,Gold);
            bar=fill.rectTransform;
            bar.pivot=new Vector2(0,.5f);
            bar.anchoredPosition=new Vector2(-384,-46);
            limit=Box(t,"Minimum",0,-46,5,44,Paper).rectTransform;
            state=Text(t,"Action","",-2,-109,789,66,41,Gold,TextAlignmentOptions.Center);
            for(int k=0;k<4;k++)
            {
                var p=ButtonLocation(k);
                keys[k]=FlightHardware.Part("ArrayKey",panel,p,false);
                keys[k].localScale=Vector3.one*Scale;
                var key=DawnFonts.WorldCanvas(keys[k],panel.TransformPoint(p+Vector3.forward*(.029f*Scale)),
                    panel.rotation*Quaternion.Euler(0,180,0),172,115).transform;
                tops[k]=FlightPanel.Panel(key,"Cap",0,0,168,109,FlightPanel.Key,1.76f);
                icons[k]=FlightPanel.Icon(key,k==0?FlightPanel.Symbol.Minus:k==1?FlightPanel.Symbol.Plus:k==2?FlightPanel.Symbol.Power:FlightPanel.Symbol.Switch,0,23,41,Paper);
                captions[k]=Text(key,"Label",k==0?"−15°":k==1?"+15°":k==2?"A 主路":"B 备用",0,-22,156,54,40,Paper,TextAlignmentOptions.Center);
            }
        }

        public void Connect(int k, Transform target)
        {
            FlightKey.Connect(target,tops[k].transform.parent,158,110);
        }

        public static Vector3 ButtonLocation(int k) => new Vector3((1.5f-k)*.214f,-.18f,0)*Scale;

        public void Touch(int key)
        {
            tapped[key]=Time.unscaledTime;
            DawnAudio.PlayAt("beep",panel.position,.21f,.85f+key*.1f);
            version=-1;
        }

        void LateUpdate()
        {
            if(!mission) return;
            if(!mission.FullPatrol || !mission.IsMissionRunning || mission.IsMissionComplete || !controls.SolarTarget.gameObject.activeInHierarchy)
            {
                if(!Mathf.Approximately(physical,shift.SolarAngle)) Snap();
                return;
            }
            if(!Mathf.Approximately(physical,shift.SolarAngle))
            {
                bool ready=Reading>=shift.MinimumSolarWatts;
                physical=Mathf.MoveTowards(physical,shift.SolarAngle,Time.deltaTime*48f);
                PoseWings();
                wafer.localRotation=Quaternion.Euler(0,0,-physical);
                if(!ready && Reading>=shift.MinimumSolarWatts)
                    DawnAudio.PlayAt("relay",panel.position,.34f,1.2f);
                if(Settled) version=-1;
            }
            for(int k=0;k<keys.Length;k++)
            {
                bool down=Time.unscaledTime-tapped[k]<.16f;
                keys[k].localPosition=ButtonLocation(k)-Vector3.forward*(down?.0038f:0);
                Color tone=down?Paper:k==2 && MeetsLoad?Mint:k<2?Color.white:Hex(0xBAD2E1);
                if(tops[k].color!=tone) tops[k].color=tone;
                bool primary=down || k==2 && MeetsLoad;
                if(captions[k].color!=(primary?Ink:Paper))
                    FlightPanel.Skin(tops[k],primary?FlightPanel.Active:FlightPanel.Key,1.76f);
                var ink=primary?Ink:Paper;
                if(icons[k].color!=ink) icons[k].color=ink;
                if(captions[k].color!=ink) captions[k].color=ink;
            }
            int degrees=Mathf.RoundToInt(physical), watts=Reading;
            int status=controls.SolarStable?4:controls.SolarReading?3:controls.SolarRejected?2:Settled?1:0;
            if(version==shift.Revision && lastStatus==status && lastDegrees==degrees && lastWatts==watts) return;
            lastStatus=status; lastDegrees=degrees; lastWatts=watts;
            version=shift.Revision;
            int load=shift.Consumption;
            bool good=MeetsLoad;
            wafer.localRotation=Quaternion.Euler(0,0,-physical);
            budget.SetText("负载 {0}  +  回充 {1} W",load,OrbitShift.ChargeReserve);
            angle.SetText(degrees>0?"+{0}°":"{0}°",degrees);
            current.SetText("{0} / {1} W",watts,shift.MinimumSolarWatts);
            current.color=good?Mint:Paper;
            // The white threshold includes the battery reserve. Use that same target
            // for the delta, including when the bus is live but recharge is not covered.
            int delta=watts-shift.MinimumSolarWatts;
            margin.SetText(delta<0?"还差 {0} W":delta>0?"富余 {0} W":"已达标",Mathf.Abs(delta));
            margin.color=delta>=0?Mint:Coral;
            bar.sizeDelta=new Vector2(760f*watts/OrbitShift.SolarRating,21);
            limit.anchoredPosition=new Vector2(-384f+760f*shift.MinimumSolarWatts/OrbitShift.SolarRating,-46);
            fill.color=good?Mint:Gold;
            if(controls.SolarStable) state.text="A 路稳定    电池回充中";
            else if(controls.SolarReading) state.text="正在读 A 路，请保持位置";
            else if(controls.SolarRejected) state.text="B 为备用，请检查 A 路";
            else if(!Settled) state.text="太阳翼转动中";
            else if(!good) state.text=degrees<0?"按 +15°，让偏角接近 0°":"按 −15°，让偏角接近 0°";
            else state.text="按 A 主路，保持 1.4 秒";
            state.color=controls.SolarRejected?Coral:good?Mint:Gold;
        }
    }
}