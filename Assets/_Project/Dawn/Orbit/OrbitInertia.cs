using SpaceStationVR.EVA;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using static SpaceStationVR.Dawn.OrbitView;
using static SpaceStationVR.Dawn.OrbitTerminal;
using Glyph=SpaceStationVR.Dawn.FlightPanel.Symbol;

namespace SpaceStationVR.Dawn
{
    // One metre scale and one set of flight data shared by F-04 and the
    // habitation module. Only StationMissionManager advances the simulation.
    public sealed class ImpulseTrainer
    {
        public enum State { Ready, Coasting, Short, Long, Hit }
        public State Phase {get;private set;}
        public float Position {get;private set;}
        public float Speed {get;private set;}
        public int Mass {get;private set;}=60;
        public int Completed {get;private set;}
        public int Attempts {get;private set;}
        public const int Impulse=48;
        public const float Goal=2.4f, HalfWidth=.24f, Length=3.6f;
        public int Serial {get;private set;}

        public void Reset()
        {
            Completed=Attempts=0;
            Mass=60;
            ResetRun();
        }
        public void ResetRun()
        {
            Phase=State.Ready;
            Speed=Position=0;
            Serial++;
        }
        public void Launch()
        {
            if(Phase!=State.Ready) return;
            Attempts++;
            Speed=Impulse/(float)Mass;
            Phase=State.Coasting;
            Serial++;
        }
        public void Counter()
        {
            if(Phase!=State.Coasting) return;
            // The equal and opposite impulse cancels the launch momentum exactly.
            // Subtracting two separately rounded speeds can leave a residual on Mono.
            Speed=0f;
            if(Mathf.Abs(Position-Goal)<=HalfWidth+.0001f)
            {
                Phase=State.Hit;
                Completed=Mathf.Max(Completed,Mass==60?1:2);
            }
            else Phase=Position<Goal?State.Short:State.Long;
            Serial++;
        }
        public void Retry()
        {
            if(Phase==State.Hit) Mass=Mass==60?90:60;
            ResetRun();
        }
        public void Advance(float delta)
        {
            if(Phase!=State.Coasting || delta<=0) return;
            Position+=delta*Speed;
            if(Position>=Length)
            {
                Position=Length;
                Speed=0;
                Phase=State.Long;
                Serial++;
            }
        }
    }

    // The optional exercise never blocks launch or changes the mission grade.
    public sealed class OrbitInertia : MonoBehaviour
    {
        ImpulseTrainer sim;
        StationMissionManager owner;
        Button fly,stop,retry;
        RectTransform sled;
        Image pulse,tail,goal;
        TMP_Text telemetry,heading,detail,resetText,number;
        const float Scale=162f,Left=-291.6f;
        int serial=-1;
        float next;
        Camera eye;
        bool field;
        static OrbitInertia focused;
        internal static bool InView => focused && focused.isActiveAndEnabled;
        void OnDisable() { if(focused==this) focused=null; }
        GraphicRaycaster pointer;
        TrackedDeviceGraphicRaycaster ray;

        internal static OrbitInertia Attach(Transform host,StationMissionManager mission,bool atGym)
        {
            RectTransform panel;
            if(atGym)
            {
                Vector3 center=host.TransformPoint(0,.351f,-.179f);
                var world=DawnFonts.WorldCanvas(host,center,host.rotation,720,360);
                world.name="Orbit_MotionBench";
                world.worldCamera=Camera.main;
                panel=(RectTransform)world.transform;
                FlightPanel.Panel(panel,"Frame",0,0,763,405,FlightPanel.Case,1.7f);
            }
            else panel=Rect(host,"DriftLab",0,0,720,360);
            var lab=panel.gameObject.AddComponent<OrbitInertia>();
            lab.sim=mission.Shift.Training;
            lab.owner=mission;
            lab.field=atGym;
            lab.eye=Camera.main;
            if(atGym)
            {
                lab.pointer=panel.gameObject.AddComponent<GraphicRaycaster>();
                lab.ray=panel.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
                lab.pointer.enabled=lab.ray.enabled=false;
            }
            lab.Build(panel);
            if(!atGym) panel.gameObject.SetActive(false);
            return lab;
        }
        public void Open()
        {
            gameObject.SetActive(true);
            serial=-1;
            Refresh();
        }
        bool CloseEnough()
        {
            if(!eye || !owner || !owner.IsMissionRunning || owner.IsMissionComplete || OrbitMenu.Blocked) return false;
            Vector3 offset=transform.position-eye.transform.position;
            return offset.sqrMagnitude<2.56f && Vector3.Dot(transform.forward,offset)>.02f;
        }
        void Build(Transform root)
        {
            const TextAlignmentOptions mid=TextAlignmentOptions.Center;
            Box(root,"Bed",0,0,720,360,Ink).raycastTarget=true;
            FlightPanel.Panel(root,"Screen",0,0,720,360,FlightPanel.Glass,2.1f);
            FlightPanel.Icon(root,Glyph.Route,-311,137,36,Ice);
            heading=Text(root,"Title","", -99,137,364,46,27,Paper);
            if(!field) ButtonAt(root,"Close",279,136,110,53,"关闭",false,()=>gameObject.SetActive(false),24);
            number=Text(root,"Complete","",133,137,166,45,23,Ice,mid);
            Box(root,"Rule",0,102,664,2,Tile);
            FlightPanel.Panel(root,"Track",0,42,651,104,FlightPanel.Well,2.4f);
            float x=Left+ImpulseTrainer.Goal*Scale;
            goal=Box(root,"Zone",x,51,ImpulseTrainer.HalfWidth*Scale*2,65,Hex(0x185750));
            for(int k=-1;k<=1;k+=2) Box(root,"Capture",x+k*ImpulseTrainer.HalfWidth*Scale,51,3,65,Mint);
            Box(root,"Rail",0,50,-2*Left,2,Muted);
            for(int k=0;k<=12;k++)
            {
                float a=Left+k*.3f*Scale;
                Box(root,"Tick",a,23,2,k%4==0?17:7,Muted);
                if(k%4==0) Text(root,"Scale",k==0?"0":(k*.3f).ToString("F1")+" m",a,7,82,28,17,Sky,mid);
            }
            sled=Rect(root,"Payload",Left,51,60,41);
            tail=Box(sled,"Trail",-27,0,16,6,Ice);
            pulse=Box(sled,"Locator",0,0,30,36,Gold);
            Box(sled,"Glass",0,3,21,13,Ink);
            Box(sled,"Mark",0,-10,14,3,Ink);
            telemetry=Text(root,"Values","",0,-34,660,40,24,Ice,mid);
            detail=Text(root,"Lesson","",0,-76,660,44,25,Paper,mid);
            fly=ButtonAt(root,"Push",-222,-132,203,62,"推离",true,()=>{if(CloseEnough())sim.Launch();},26);
            stop=ButtonAt(root,"Brake",0,-132,203,62,"反推",true,()=>{if(CloseEnough())sim.Counter();},26);
            retry=ButtonAt(root,"Retry",222,-132,203,62,"重置",false,()=>{if(CloseEnough())sim.Retry();},25);
            resetText=retry.transform.Find("Orbit_Caption").GetComponent<TMP_Text>();
            Refresh();
        }
        void Update()
        {
            if(!owner) return;
            bool live=CloseEnough();
            if(live && Vector3.Dot(eye.transform.forward,(transform.position-eye.transform.position).normalized)>.84f)
                focused=this;
            else if(focused==this) focused=null;
            if(field)
            {
                if(pointer.enabled!=live) pointer.enabled=live;
                if(ray.enabled!=live) ray.enabled=live;
            }
            if(!live && !field && !OrbitMenu.Blocked) { gameObject.SetActive(false); return; }
            if(serial!=sim.Serial) Refresh();
            if(sim.Phase!=ImpulseTrainer.State.Coasting || OrbitMenu.Blocked) return;
            sled.anchoredPosition=new Vector2(Left+sim.Position*Scale,51);
            tail.rectTransform.sizeDelta=new Vector2(16+6*Mathf.Sin(Time.time*18),6);
            if(Time.time<next) return;
            next=Time.time+.08f;
            Readout();
        }
        void Readout()
        {
            telemetry.text=$"{sim.Mass} kg       冲量  {ImpulseTrainer.Impulse} N·s       速度  {sim.Speed:F2} m/s       位移  {sim.Position:F2} m";
        }
        void Refresh()
        {
            serial=sim.Serial;
            var state=sim.Phase;
            bool flying=state==ImpulseTrainer.State.Coasting;
            bool ready=state==ImpulseTrainer.State.Ready;
            bool hit=state==ImpulseTrainer.State.Hit;
            heading.text=sim.Mass==60?"01   惯性训练  /  空载":"02   惯性训练  /  携带工具";
            number.text="完成  "+sim.Completed+" / 2";
            fly.interactable=ready;
            stop.interactable=flying;
            retry.interactable=!ready;
            resetText.text=hit?(sim.Mass==60?"增加载荷":"重新练习"):"重置";
            sled.anchoredPosition=new Vector2(Left+sim.Position*Scale,51);
            tail.enabled=flying;
            pulse.color=hit?Mint:ready || flying?Gold:Coral;
            goal.color=hit?Hex(0x247461):Hex(0x174D4B);
            detail.color=hit?Mint:flying || ready?Paper:Gold;
            detail.text=ready?(sim.Mass==60?"先推离，等滑块中心进入绿区时反推，让它停住。":"多带 30 kg 工具，同样推一次，会更快还是更慢？"):
                flying?"没有合外力时会保持匀速。进入绿区后，施加反向冲量。":
                hit?(sim.Mass==60?"停稳了！相反的等量冲量抵消动量。试试带上工具。":"同样的冲量，质量变为 1.5 倍，速度变为原来的 2/3。"):
                state==ImpulseTrainer.State.Short?$"距目标还差 {ImpulseTrainer.Goal-sim.Position:F2} m。再试一次，晚一点反推。":
                sim.Position>=ImpulseTrainer.Length?"滑块撞到缓冲端。没有阻力时，要靠反推减速。":
                $"越过中心 {sim.Position-ImpulseTrainer.Goal:F2} m。重置再试，稍早一点反推。";
            Readout();
        }
    }
}
