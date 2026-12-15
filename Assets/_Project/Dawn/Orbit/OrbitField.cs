using SpaceStationVR.EVA;
using SpaceStationVR.Stage5;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // Rigid blades and hinged dust cover. The indicated temperatures are from the same experiment as the controls.
    [DefaultExecutionOrder(1035)]
    public sealed class OrbitField : MonoBehaviour
    {
        EVAStage4Controller stage;
        OrbitShift model;
        Transform lid, equipment;
        BoxCollider cover;
        public Transform CoverTarget => equipment;

        // Keep the existing XRI registration, but project its centre onto the visible radiator.
        // The original MLI proxy was large enough to intercept taps on the adjacent switch.
        public void AlignCover()
        {
            if(!cover || !equipment) return;
            cover.center=cover.transform.InverseTransformPoint(equipment.TransformPoint(0,0,.061f));
        }
        readonly Transform[] blades=new Transform[6];
        readonly Image[] keys=new Image[2];
        readonly TMP_Text[] labels=new TMP_Text[2];
        TMP_Text value, action, caption;
        Image lockIcon, keycap, mercury;
        float explainUntil;
        int gate=-1;

        public void Connect(int i,Transform target) =>
            FlightKey.Connect(target,keys[i].transform.parent,162,112,.06f);
        public void Interlock()
        {
            explainUntil=Time.unscaledTime+1.75f;
            gate=-1;
        }
        float openness, exposure;
        int version=-1;
        bool wasOpen;
        public bool Opened => openness>.97f;
        public Transform Radiator => equipment;
        public static Vector3 RadiatorAnchor => new Vector3(.521f,.362f,.534f);
        public static Vector3 Pad(int i) => new Vector3(i==0?.617f:.426f,.083f,.564f);

        public static void Support(Transform board,Transform root,Vector3 centre)
        {
            var origin=new GameObject("Pivot").transform;
            origin.SetParent(board,false);
            origin.localPosition=centre-Vector3.forward*.376f;
            var column=board.gameObject.AddComponent<Stage5Strut>();
            column.radius=.031f;
            column.from=origin;
            column.to=root;
        }

        static TMP_Text Anchor(Transform group,string name,Vector3 local,float font,float width,Color color)
        {
            Transform canvas=group.Find(name);
            if(!canvas) return null;
            canvas.localPosition=local;
            var t=canvas.GetComponentInChildren<TMP_Text>(true);
            if(!t) return null;
            t.color=color;
            t.fontSize=font;
            t.enableAutoSizing=true;
            t.fontSizeMin=font*.68f;
            t.fontSizeMax=font;
            t.enableWordWrapping=false;
            t.rectTransform.sizeDelta=new Vector2(width,70);
            return t;
        }

        static void Hide(Transform group,params string[] ids)
        {
            foreach(var id in ids)
            {
                var t=group.Find(id);
                if(t && t.TryGetComponent<MeshRenderer>(out var r)) r.enabled=false;
            }
        }

        public static void Foot(Transform group,Transform mount)
        {
            Vector3 centre=new Vector3(0,.085f,.009f);
            FlightHardware.Part("FootBoard",group,centre,false);
            Hide(group,"Stage4_ArmDockPanel","Stage4_ArmDockButton","Stage4_ArmTourButton");
            Support(group,mount,centre);
            Anchor(group,"Stage4_ArmDockText",new Vector3(0,.177f,.026f),32,488,Paper);
            var dock=Anchor(group,"Stage4_ArmDockButton_Label",new Vector3(0,0,.031f),33,345,Gold);
            var tour=Anchor(group,"Stage4_ArmTourText",new Vector3(0,0,.031f),29,345,Mint);
            FlightPanel.Bezel(dock,FlightPanel.Symbol.Lock,347,102,true,33);
            FlightPanel.Bezel(tour,FlightPanel.Symbol.Orbit,347,102,false,29);
            FlightKey.Connect(group.Find("Stage4_ArmDockButton"),dock.transform.parent,342,101,.067f);
            FlightKey.Connect(group.Find("Stage4_ArmTourButton"),tour.transform.parent,342,101,.067f);
            group.Find("Stage4_ArmDockLamp").localPosition=new Vector3(.219f,0,.029f);
            var marks=DawnFonts.WorldCanvas(group,group.TransformPoint(0,.112f,.024f),
                group.rotation*Quaternion.Euler(0,180,0),446,40).transform;
            Box(marks,"Scale",0,0,424,3,Muted);
            for(int i=-10;i<=10;i++)
                Box(marks,"Tick",i*20,0,3,i%5==0?22:9,i==0?Mint:Muted);
        }

        public void Install(EVAStage4Controller owner, StationMissionManager mission, Transform mount)
        {
            stage=owner;
            model=mission.Shift;
            var t=transform;
            var centre=new Vector3(0,.215f,.526f);
            FlightHardware.Part("BlanketBoard",t,centre,false);
            Support(t,mount,centre);
            Hide(t,"Stage4_ThermalBracket","Stage4_Thermal_Control","Stage4_Thermal_Marker");
            FlightHardware.Hide(mount);
            cover=mount.GetComponent<BoxCollider>();
            if(cover)
            {
                Vector3 scale=mount.lossyScale;
                cover.size=new Vector3(.175f/Mathf.Abs(scale.x),.175f/Mathf.Abs(scale.y),.175f/Mathf.Abs(scale.z));
            }
            t.Find("Stage4_Thermal_Marker").localPosition=RadiatorAnchor;
            Anchor(t,"Stage4_Thermal_Title",new Vector3(0,.355f,.543f),28,485,Sky).text="穹顶热控  /  背阳面";
            value=Anchor(t,"Stage4_Thermal_Status",new Vector3(0,.294f,.544f),34,478,Paper);
            action=Anchor(t,"Stage4_Thermal_Control_Label",new Vector3(0,.13f,.552f),32,338,Gold);
            FlightPanel.Bezel(action,FlightPanel.Symbol.Lock,349,103,false,32);
            var face=action.transform.parent;
            lockIcon=face.Find("Symbol_Lock").GetComponent<Image>();
            keycap=face.Find("Keycap").GetComponent<Image>();
            FlightKey.Connect(t.Find("Stage4_Thermal_Control"),face,342,101,.065f);
            t.Find("Stage4_Thermal_Lamp").localPosition=new Vector3(.219f,.13f,.555f);
            caption=Anchor(t,"Stage4_Thermal_MarkLabel",new Vector3(0,.215f,.544f),24,483,Gold);
            caption.text="调节百叶  /  加速模拟";
            var dial=DawnFonts.WorldCanvas(t,t.TransformPoint(0,.252f,.544f),
                t.rotation*Quaternion.Euler(0,180,0),445,24).transform;
            Box(dial,"Scale",0,0,432,8,Slate);
            Box(dial,"Cold",-132,0,168,8,Hex(0x376794));
            Box(dial,"Range",-6,0,108,8,Hex(0x4CA375));
            Box(dial,"Hot",132,0,168,8,Hex(0x8D4632));
            mercury=Box(dial,"Probe",0,0,7,21,Paper);
            mercury.enabled=false;
            equipment=new GameObject("Orbit_RadiatorBed").transform;
            equipment.SetParent(t,false);
            equipment.localPosition=RadiatorAnchor;
            FlightHardware.Part("Radiator",equipment,Vector3.zero,false);
            lid=FlightHardware.Part("HeatDoor",equipment,new Vector3(.167f,0,.078f),false);
            for(int i=0;i<6;i++)
                blades[i]=FlightHardware.Part("Blade",equipment,new Vector3(0,.012f+(i-2.5f)*.052f,.04f),false);
            for(int i=0;i<2;i++)
            {
                var p=Pad(i);
                FlightHardware.Part("ArrayKey",t,p,false);
                var c=DawnFonts.WorldCanvas(t,t.TransformPoint(p+Vector3.forward*.029f),t.rotation*Quaternion.Euler(0,180,0),176,117).transform;
                keys[i]=FlightPanel.Panel(c,"Cap",0,0,168,109,FlightPanel.Lens,1.8f);
                FlightPanel.Icon(c,i==0?FlightPanel.Symbol.Shut:FlightPanel.Symbol.Open,0,23,39,Paper);
                labels[i]=Text(c,"Action",i==0?"收拢":"展开",0,-20,149,54,31,Muted,TextAlignmentOptions.Center);
            }
            ResetForShift();
        }

        public void ResetForShift()
        {
            gate=version=-1;
            explainUntil=0;
            openness=0;
            exposure=model.LouversOpen?1:0;
            ApplyPose();
        }

        void ApplyPose()
        {
            lid.localRotation=Quaternion.Euler(0,Mathf.SmoothStep(0,161,openness),0)*Quaternion.Euler(0,0,180);
            for(int i=0;i<blades.Length;i++)
                blades[i].localRotation=Quaternion.Euler(77*exposure,0,0);
        }

        void LateUpdate()
        {
            bool open=stage.ThermalOpen && !stage.Latching;
            float prev=openness, prevBlade=exposure;
            openness=Mathf.MoveTowards(openness,open?1:0,Time.deltaTime*2.9f);
            exposure=Mathf.MoveTowards(exposure,model.LouversOpen?1:0,Time.deltaTime*2.34f);
            if(prev!=openness || prevBlade!=exposure) ApplyPose();
            bool denial=open && !model.TemperatureSafe && Time.unscaledTime<explainUntil;
            int state=stage.ThermalDone?5:stage.Latching?4:!open?0:model.TemperatureSafe?3:denial?6:model.HeatTrial?2:1;
            if(wasOpen==open && version==model.Revision && gate==state) return;
            wasOpen=open;
            version=model.Revision;
            gate=state;
            bool ready=state==0 || state==3;
            bool warning=state==6;
            FlightPanel.Skin(keycap,ready?FlightPanel.Active:FlightPanel.Key,1.45f);
            lockIcon.sprite=FlightPanel.Cell(32+(int)(state==0?FlightPanel.Symbol.Open:state==5?FlightPanel.Symbol.Check:FlightPanel.Symbol.Lock));
            lockIcon.color=action.color=ready?Ink:warning?Coral:state==5?Mint:Sky;
            mercury.enabled=open || stage.ThermalDone;
            mercury.rectTransform.anchoredPosition=new Vector2(Mathf.Clamp(model.ApparatusTemperature*10.8f-232f,-216f,216f),0);
            if(open)
            {
                value.text=$"{model.ApparatusTemperature:F0} °C      目标 16–26 °C";
                value.color=model.TemperatureSafe?Mint:model.HeatTrial?Paper:Gold;
                action.text=model.TemperatureSafe?"合盖锁止":model.HeatTrial?"模拟换热中":warning?"温度未达标":"等待调温";
                caption.color=model.TemperatureSafe?Mint:Gold;
                caption.text=model.HeatTrial?"正在模拟辐射换热":model.TemperatureSafe?"温度达标，可以锁止":
                    model.ApparatusTemperature>26?"展开百叶，增加散热":"收拢百叶，减少散热";
            }
            else
            {
                value.color=stage.ThermalDone?Mint:Paper;
                if(stage.ThermalDone) value.text=$"{model.ApparatusTemperature:F0} °C    已复位";
            }
            for(int i=0;i<2;i++)
            {
                bool highlight=open && model.HeatMeasured && model.LouversOpen==(i==1);
                keys[i].color=highlight?Hex(0x1B817F):open?Hex(0x415E70):Hex(0x253749);
                labels[i].color=highlight?Paper:open?Paper:Muted;
            }
        }
    }
}