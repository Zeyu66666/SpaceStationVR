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
        string lastMessage="";
        public TMP_Text Status => state;
        public bool Settled => shift!=null && Mathf.Abs(physical-shift.SolarAngle)<.2f;
        public float WingAngle => physical;

        public void Install(EVAStage4Controller owner,StationMissionManager manager,Transform board,Transform hub)
        {
            controls=owner;
            mission=manager;
            shift=manager.Shift;
            panel=board;
            if(FlightHardware.Prepare("Expedition"))
            {
                FlightHardware.Part("ArrayBoard",panel,Vector3.zero,false);
                BuildWing(0,hub.parent);
                foreach(var root in FindObjectsOfType<Transform>(true))
                {
                    if(root.name!="Ext_SolarWing_Starboard") continue;
                    BuildWing(1,root);
                    break;
                }
            }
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
                glass.SetTexture("_Surface",Resources.Load<Texture2D>("Orbit/Grain"));
                const float w=.418f,h=.774f;
                laminate=new Mesh {name="PV glass"};
                laminate.vertices=new[]{new Vector3(-w,-h,0),new Vector3(-w,h,0),new Vector3(w,h,0),new Vector3(w,-h,0)};
                laminate.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
                laminate.triangles=new[]{0,1,2,0,2,3};
                laminate.RecalculateBounds();
                laminate.UploadMeshData(true);
            }
            int side=index==0?1:-1;
            foreach(var r in parent.GetComponentsInChildren<MeshRenderer>(true))
                if(r.name.StartsWith("Solar_")) r.enabled=false;
            Vector3 c=new Vector3(2.18f*side,.18f,4.55f);
            var hub=FlightHardware.Group("ArrayRoot",parent,c,side==1?Quaternion.identity:Quaternion.Euler(0,180,0));
            FlightHardware.Part("ArrayHub",hub,Vector3.zero,false);
            var rotor=shafts[index]=FlightHardware.Group("Gimbal",parent,c,Quaternion.identity);
            for(int j=0;j<12;j++)
            {
                float x=(1.18f+.465f+.93f*j)*side;
                var beam=FlightHardware.Part("ArrayBeam",rotor,new Vector3(x,0,0),false);
                if(side<0) beam.localRotation=Quaternion.Euler(0,0,180);
                for(int k=0;k<2;k++)
                {
                    var cell=new GameObject("PV laminate",typeof(MeshFilter),typeof(MeshRenderer));
                    cell.transform.SetParent(beam,false);
                    cell.transform.localPosition=new Vector3(0,k==0?.945f:-.945f,.006f);
                    cell.GetComponent<MeshFilter>().sharedMesh=laminate;
                    var draw=cell.GetComponent<MeshRenderer>();
                    draw.sharedMaterial=glass;
                    draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    draw.receiveShadows=false;
                }
            }
        }

        void PoseWings()
        {
            // The exercise adjusts the port drive. The opposite wing remains on automatic tracking.
            for(int i=0;i<2;i++)
                if(shafts[i]) shafts[i].rotation=Quaternion.AngleAxis(-147.5f+(i==0?physical:0f),Vector3.right);
        }

        void BuildMeter()
        {
            var readout=DawnFonts.WorldCanvas(panel,panel.TransformPoint(0,.085f,.014f),
                panel.rotation*Quaternion.Euler(0,180,0),837,335);
            readout.name="Stage4_Solar_Status";
            var t=readout.transform;
            FlightPanel.Panel(t,"Glass",0,0,837,335,FlightPanel.Face);
            FlightPanel.Panel(t,"Header",0,132,827,65,FlightPanel.Glass,2.55f);
            Text(t,"Title","太阳翼  /  追光", -225,135,342,53,33,Paper);
            budget=Text(t,"Budget","",158,135,468,52,28,Sky,TextAlignmentOptions.Right);
            current=Text(t,"Output","",-19,51,422,80,51,Paper,TextAlignmentOptions.Center);
            margin=Text(t,"Net","",243,47,288,58,30,Ice,TextAlignmentOptions.Right);
            angle=Text(t,"Angle","",-311,0,187,56,29,Gold,TextAlignmentOptions.Center);
            // Three parallel incident rays on a rotating wafer. A flat wafer indicates normal incidence.
            for(int j=0;j<3;j++) Box(t,"Ray",-349+j*38,82,3,33,Gold);
            wafer=Rect(t,"Tracker",-311,54,114,12);
            Box(wafer,"Cell",0,0,108,10,Ice);
            Box(wafer,"Normal",0,13,3,26,Paper);
            Box(wafer,"Axis",0,0,10,10,Paper);
            Box(t,"Nominal",-4,-46,760,21,Tile);
            fill=Box(t,"Power",0,-46,760,21,Gold);
            bar=fill.rectTransform;
            bar.pivot=new Vector2(0,.5f);
            bar.anchoredPosition=new Vector2(-384,-46);
            limit=Box(t,"Minimum",0,-46,5,44,Paper).rectTransform;
            state=Text(t,"Action","",-2,-109,789,66,33,Gold,TextAlignmentOptions.Center);
            for(int k=0;k<4;k++)
            {
                var p=ButtonLocation(k);
                keys[k]=FlightHardware.Part("ArrayKey",panel,p,false);
                var key=DawnFonts.WorldCanvas(keys[k],panel.TransformPoint(p+Vector3.forward*.029f),
                    panel.rotation*Quaternion.Euler(0,180,0),172,115).transform;
                tops[k]=FlightPanel.Panel(key,"Cap",0,0,168,109,FlightPanel.Lens,1.76f);
                icons[k]=FlightPanel.Icon(key,k==0?FlightPanel.Symbol.Minus:k==1?FlightPanel.Symbol.Plus:k==2?FlightPanel.Symbol.Power:FlightPanel.Symbol.Switch,0,23,41,Paper);
                captions[k]=Text(key,"Label",k==0?"-15°":k==1?"+15°":k==2?"A 主路":"B 备用",0,-22,150,54,32,Paper,TextAlignmentOptions.Center);
            }
        }

        public void Connect(int k, Transform target)
        {
            FlightKey.Connect(target,tops[k].transform.parent,158,110);
        }

        public static Vector3 ButtonLocation(int k) => new Vector3((1.5f-k)*.214f,-.18f,0);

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
                physical=Mathf.MoveTowards(physical,shift.SolarAngle,Time.deltaTime*61f);
                PoseWings();
                wafer.localRotation=Quaternion.Euler(0,0,-physical);
                if(Settled) version=-1;
            }
            for(int k=0;k<keys.Length;k++)
            {
                bool down=Time.unscaledTime-tapped[k]<.16f;
                keys[k].localPosition=ButtonLocation(k)-Vector3.forward*(down?.007f:0);
                Color tone=down?Paper:k==2 && shift.Tracking && Settled?Mint:k<2?Hex(0x3F667B):Hex(0x394F62);
                if(tops[k].color!=tone) tops[k].color=tone;
                var ink=tone==Mint||tone==Paper?Ink:Paper;
                if(icons[k].color!=ink) icons[k].color=ink;
                if(captions[k].color!=ink) captions[k].color=ink;
            }
            string message=controls.SolarStatus;
            if(version==shift.Revision && lastMessage==message) return;
            lastMessage=message;
            version=shift.Revision;
            int watts=shift.SolarWatts, load=shift.Consumption;
            bool good=shift.Tracking;
            wafer.localRotation=Quaternion.Euler(0,0,-physical);
            budget.text=$"负载 {load} W   +   回充 {OrbitShift.ChargeReserve} W";
            angle.text=$"{shift.SolarAngle:+0;-0;0}°";
            current.text=$"{watts} / {shift.MinimumSolarWatts} W";
            current.color=good?Mint:Paper;
            margin.text=watts>=load?$"可回充 {watts-load} W":$"缺电 {load-watts} W";
            margin.color=watts>=load?Sky:Coral;
            bar.sizeDelta=new Vector2(760f*watts/OrbitShift.SolarRating,21);
            limit.anchoredPosition=new Vector2(-384f+760f*shift.MinimumSolarWatts/OrbitShift.SolarRating,-46);
            fill.color=good?Mint:Gold;
            if(controls.SolarStable) state.text="A 路稳定    太阳翼正在给电池回充";
            else if(controls.SolarReading) state.text="正在读取 A 路，请在操作台前保持位置";
            else if(controls.SolarRejected) state.text="B 路是备用电路，本次检查 A 主路";
            else if(!Settled) state.text="太阳翼转动中";
            else if(!good) state.text="用 ±15° 缩小偏角，让输出达到白线";
            else state.text="功率达标，按 A 主路读取并保持 1.4 秒";
            state.color=controls.SolarRejected?Coral:good?Mint:Gold;
        }
    }
}