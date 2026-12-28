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
        Transform helpTarget;
        readonly Transform[] blades=new Transform[6];
        readonly Transform[] hinges=new Transform[4];
        readonly Transform[] wings=new Transform[4];
        readonly Image[] keys=new Image[2], symbols=new Image[2];
        readonly TMP_Text[] labels=new TMP_Text[2];
        Image helpCap;
        TMP_Text helpLabel;
        TMP_Text value, action, caption;
        Image lockIcon, keycap, mercury;
        float explainUntil, openness, exposure;
        bool wrongWay;
        int gate=-1, lastTemp=int.MinValue, track=-1, lastExtra=-1;
        public Transform CoverTarget => stage.ThermalControl;
        public Transform Radiator => equipment;
        public Transform Lid => lid;
        public string CaptionText => caption ? caption.text : "";
        public Transform Blade(int i) => blades[i];
        public Transform Hinge(int i) => hinges[i];
        public Transform Wing(int i) => wings[i];
        public bool Opened => openness>=1;
        public bool Seated => lid && openness==0 && Quaternion.Angle(lid.localRotation,Quaternion.identity)<.05f;
        public bool Settled => exposure==(model.LouversOpen?1:0);
        // Keep the physical dock face larger than the drawn cap, including its 1.4% hover pulse.
        internal const float DockCapWidthMm = 347f, DockCapHeightMm = 102f;
        internal static Vector3 DockKeyHitSize => new Vector3(
            (DockCapWidthMm + 23f) * .001f, (DockCapHeightMm + 16f) * .001f, .026f);
        public static Vector3 Switch => new Vector3(.131f,-.083f,.026f);
        public static Vector3 HelpPad => new Vector3(-.198f,.098f,.026f);
        public static Vector3 BodySize => new Vector3(.524f,.311f,.17f);
        public static Vector3 Pad(int i) => new Vector3(i==0?-.032f:-.167f,-.083f,.026f);

        public void Connect(int i,Transform target) =>
            FlightKey.Connect(target,keys[i].transform.parent,114,81,.05f);
        public void ConnectHelp(Transform target)
        {
            if(!helpCap || !target) return;
            helpTarget=target;
            FlightKey.Connect(target,helpCap.transform.parent,86,42,.05f);
            helpTarget.gameObject.SetActive(helpCap.transform.parent.gameObject.activeSelf);
        }
        public void Interlock(bool direction=false)
        {
            wrongWay=direction;
            explainUntil=Time.time+2.2f;
            gate=-1;
        }
        public void ClearInterlock()
        {
            wrongWay=false;
            explainUntil=0;
            gate=-1;
        }

        public static void Support(Transform board,Transform root,Vector3 centre,float depth=.376f)
        {
            var origin=new GameObject("Pivot").transform;
            origin.SetParent(board,false);
            origin.localPosition=centre-Vector3.forward*depth;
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
            // The board stays on station while the foot plate travels with the
            // manipulator. Anchor its brace outside the departure lane on the hull.
            // Port side keeps the support clear of the starboard freight arm.
            var normal=new Vector3(-.56f,.8285f,0).normalized;
            FlightHardware.Prepare("Cooling");
            var socket=FlightHardware.Part("HeatSocket",group.parent,Vector3.zero,false);
            socket.SetPositionAndRotation(new Vector3(0,.28f,mount.position.z+.23f)+normal*2.868f,
                Quaternion.LookRotation(normal,Vector3.forward));
            // Raise the diagonal over the 07-08 hand-over and reel path.
            // Both members have explicit endpoints for the glove clearance test.
            var foot=FlightHardware.Group("DockFoot",socket,socket.TransformPoint(0,0,.077f),socket.rotation);
            var pin=FlightHardware.Group("DockPost",foot,foot.position+normal*1.24f,socket.rotation);
            var mast=foot.gameObject.AddComponent<Stage5Strut>();
            mast.from=foot;
            mast.to=pin;
            mast.radius=.043f;
            var collar=new Stage5Mesh();
            var z=Vector3.forward;
            collar.Cylinder(-z*.112f,-z*.083f,.052f,16);
            collar.Cylinder(-z*.068f,z*.026f,.059f,16);
            collar.Cylinder(-Vector3.up*.073f,Vector3.up*.073f,.041f,16);
            collar.Build("DockSwivel",Stage5Surface.Brushed,pin,false);
            // Recess the tube into the rear swivel instead of exposing its end cap.
            Support(group,pin,centre,.355f);
            Anchor(group,"Stage4_ArmDockText",new Vector3(0,.177f,.026f),32,488,Paper);
            var dock=Anchor(group,"Stage4_ArmDockButton_Label",new Vector3(0,0,.031f),33,345,Gold);
            var tour=Anchor(group,"Stage4_ArmTourText",new Vector3(0,0,.031f),29,345,Mint);
            FlightPanel.Bezel(dock,FlightPanel.Symbol.Lock,DockCapWidthMm,DockCapHeightMm,true,33);
            FlightPanel.Bezel(tour,FlightPanel.Symbol.Orbit,DockCapWidthMm,DockCapHeightMm,false,29);
            FlightKey.Connect(group.Find("Stage4_ArmDockButton"),dock.transform.parent,342,101,.067f);
            FlightKey.Connect(group.Find("Stage4_ArmTourButton"),tour.transform.parent,342,101,.067f);
            group.Find("Stage4_ArmDockLamp").localPosition=new Vector3(.219f,0,.029f);
            var marks=DawnFonts.WorldCanvas(group,group.TransformPoint(0,.112f,.024f),
                group.rotation*Quaternion.Euler(0,180,0),446,40).transform;
            Box(marks,"Scale",0,0,424,3,Muted);
            for(int i=-10;i<=10;i++)
                Box(marks,"Tick",i*20,0,3,i%5==0?22:9,i==0?Mint:Muted);
        }

        // The four flight-model hardpoints are embedded in the cylindrical hull.
        // Derive their radial axes in station space, keeping the moving bodies wholly
        // separate from the articulated hand controller. Only the serviced wing has
        // an accessible drive hatch and six independently journalled reflectors.
        void Mount(Transform source,int index)
        {
            var radial=new Vector3(source.position.x,source.position.y-.28f,0).normalized;
            var span=(index==0 || index==3)?Vector3.forward:Vector3.back;
            var orientation=Quaternion.LookRotation(Vector3.Cross(span,-radial),-radial);
            Vector3 axis=source.position+radial*.04f;
            var hinge=hinges[index]=FlightHardware.Group("Trunnion_"+index,source.parent,axis,orientation);
            FlightHardware.Part("HeatHinge",hinge,Vector3.zero,false);
            var rotor=wings[index]=FlightHardware.Group("HeatWing_"+index,hinge,axis,orientation);
            var bed=FlightHardware.Part(index==0?"HeatFrame":"HeatBank",rotor,Vector3.down*.51f,false);
            if(index==0)
            {
                equipment=bed;
                lid=FlightHardware.Part("HeatGate",bed,new Vector3(2.498f,0,.163f),false);
                for(int i=0;i<blades.Length;i++)
                    blades[i]=FlightHardware.Part("HeatVane",bed,new Vector3(-.4335f,(i-2.5f)*.144f,.145f),false);
            }
            FlightHardware.Hide(source);
        }

        public void Install(EVAStage4Controller owner, StationMissionManager mission, Transform mount)
        {
            stage=owner;
            model=mission.Shift;
            if(!FlightHardware.Prepare("Cooling")) {enabled=false;return;}
            var t=transform;
            foreach(var node in t.parent.parent.GetComponentsInChildren<Transform>(true))
            {
                switch(node.name)
                {
                    case "Ext_Radiator_R_Upper": Mount(node,0); break;
                    case "Ext_Radiator_L_Upper": Mount(node,1); break;
                    case "Ext_Radiator_R_Lower": Mount(node,2); break;
                    case "Ext_Radiator_L_Lower": Mount(node,3); break;
                    default:
                        if(node.name.StartsWith("Ext_RadiatorRibs_",System.StringComparison.Ordinal))
                            FlightHardware.Hide(node);
                        break;
                }
            }
            for(int i=0;i<wings.Length;i++)
                if(!wings[i]) { Debug.LogError("[Orbit] Missing radiator mount "+i); enabled=false;return; }

            FlightHardware.Part("CoolPanel",t,Vector3.zero,false);
            var normal=new Vector3(-.567f,.824f,0).normalized;
            var socket=FlightHardware.Part("HeatSocket",t.parent,Vector3.zero,false);
            socket.SetPositionAndRotation(new Vector3(0,.28f,t.position.z)+normal*2.92f,
                Quaternion.LookRotation(normal,Vector3.forward));
            var clamp=FlightHardware.Group("CoolStand",socket,socket.TransformPoint(0,0,.077f),socket.rotation);
            Support(t,clamp,Vector3.forward*.176f);
            Hide(t,"Stage4_ThermalBracket","Stage4_Thermal_Control","Stage4_Thermal_Marker");
            FlightHardware.Hide(mount);
            // After a successful retrofit the visible panel is the only open/lock input.
            // Keep the scene checkpoint and model transform; remove the invisible competing input.
            var legacy=mount.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRSimpleInteractable>();
            if(legacy)
            {
                legacy.enabled=false;
                foreach(var hit in legacy.colliders)
                    if(hit) hit.enabled=false;
            }
            var marker=t.Find("Stage4_Thermal_Marker");
            marker.SetParent(equipment,false);
            marker.localPosition=new Vector3(1.804f,0,.13f);
            Anchor(t,"Stage4_Thermal_Title",new Vector3(.018f,.102f,.021f),23,310,Sky).text="穹顶热控  /  辐射翼";
            var helpCanvas=DawnFonts.WorldCanvas(t,t.TransformPoint(HelpPad+Vector3.forward*.003f),
                t.rotation*Quaternion.Euler(0,180,0),90,46).transform;
            helpCap=FlightPanel.Panel(helpCanvas,"Cap",0,0,86,42,FlightPanel.Key,2.0f);
            helpLabel=Text(helpCanvas,"Action","提示",0,0,78,34,20,Ice,TextAlignmentOptions.Center);
            helpCanvas.gameObject.SetActive(false);
            value=Anchor(t,"Stage4_Thermal_Status",new Vector3(0,.061f,.021f),32,438,Paper);
            action=Anchor(t,"Stage4_Thermal_Control_Label",Switch+Vector3.forward*.003f,25,177,Gold);
            FlightPanel.Bezel(action,FlightPanel.Symbol.Lock,187,80,false,25);
            var face=action.transform.parent;
            lockIcon=face.Find("Symbol_Lock").GetComponent<Image>();
            keycap=face.Find("Keycap").GetComponent<Image>();
            FlightKey.Connect(t.Find("Stage4_Thermal_Control"),face,184,80,.05f);
            t.Find("Stage4_Thermal_Lamp").localPosition=new Vector3(.205f,.098f,.022f);
            caption=Anchor(t,"Stage4_Thermal_MarkLabel",new Vector3(0,-.011f,.021f),22,429,Gold);
            var dial=DawnFonts.WorldCanvas(t,t.TransformPoint(0,.024f,.021f),
                t.rotation*Quaternion.Euler(0,180,0),440,20).transform;
            // Linear 0–42 °C scale. The green segment spans exactly 16–26 °C.
            Box(dial,"Scale",0,0,420,7,Slate);
            Box(dial,"Range",0,0,100,7,Hex(0x4CA375));
            Box(dial,"Low",-50,0,2,13,Mint);
            Box(dial,"High",50,0,2,13,Mint);
            mercury=Box(dial,"Probe",0,0,6,17,Paper);
            for(int i=0;i<2;i++)
            {
                var c=DawnFonts.WorldCanvas(t,t.TransformPoint(Pad(i)+Vector3.forward*.003f),
                    t.rotation*Quaternion.Euler(0,180,0),119,86).transform;
                keys[i]=FlightPanel.Panel(c,"Cap",0,0,114,81,FlightPanel.Key,1.76f);
                symbols[i]=FlightPanel.Icon(c,i==0?FlightPanel.Symbol.Shut:FlightPanel.Symbol.Open,0,17,31,Paper);
                labels[i]=Text(c,"Action",i==0?"收拢":"展开",0,-16,108,41,26,Muted,TextAlignmentOptions.Center);
            }
            ResetForShift();
        }

        public void ResetForShift()
        {
            track=model.Variant;
            gate=-1;
            lastExtra=-1;
            lastTemp=int.MinValue;
            explainUntil=openness=0;
            wrongWay=false;
            exposure=model.LouversOpen?1:0;
            if(lid) ApplyPose();
        }

        void ApplyPose()
        {
            lid.localRotation=Quaternion.AngleAxis(Mathf.SmoothStep(0,161,openness),Vector3.up);
            float travel=Mathf.SmoothStep(0,1,exposure);
            var vane=Quaternion.AngleAxis(77*travel,Vector3.right);
            var wing=Quaternion.AngleAxis(Mathf.Lerp(-21,18,travel),Vector3.right);
            for(int i=0;i<wings.Length;i++) wings[i].localRotation=wing;
            for(int i=0;i<blades.Length;i++) blades[i].localRotation=vane;
        }

        void LateUpdate()
        {
            if(model.Variant!=track) ResetForShift();
            if(OrbitMenu.Blocked) return;
            bool open=stage.ThermalOpen && !stage.Latching;
            float prev=openness, prevBlade=exposure;
            openness=Mathf.MoveTowards(openness,open?1:0,Time.deltaTime*2.05f);
            exposure=Mathf.MoveTowards(exposure,model.LouversOpen?1:0,Time.deltaTime*1.15f);
            if(prev!=openness || prevBlade!=exposure) ApplyPose();
            bool denial=open && !model.TemperatureSafe && !model.HeatTrial && Time.time<explainUntil;
            int state=stage.ThermalDone?5:stage.Latching?4:!open?0:!Opened?7:model.TemperatureSafe?3:denial?6:model.HeatTrial?2:1;
            int degrees=Mathf.RoundToInt(model.ApparatusTemperature);
            int extra=(model.ThermalHelpUsed?1:0)+(model.ThermalWrongTrial?2:0)+(model.ThermalMistakes>0?4:0)+(model.LouversOpen?8:0);
            if(gate==state && lastTemp==degrees && lastExtra==extra) return;
            lastTemp=degrees;
            lastExtra=extra;
            gate=state;
            bool ready=state==0 || state==3;
            bool warning=state==6 || (state==2 && model.ThermalWrongTrial);
            FlightPanel.Skin(keycap,ready?FlightPanel.Active:FlightPanel.Key,1.45f);
            lockIcon.sprite=FlightPanel.Cell(32+(int)(state==0?FlightPanel.Symbol.Open:state==5?FlightPanel.Symbol.Check:FlightPanel.Symbol.Lock));
            lockIcon.color=action.color=ready?Ink:warning?Coral:state==5?Mint:Sky;
            mercury.rectTransform.anchoredPosition=new Vector2(Mathf.Clamp(model.ApparatusTemperature*10-210,-210,210),0);
            value.SetText(state==5?"{0} °C      已复位":"{0} °C      目标 16–26 °C",degrees);
            value.color=model.TemperatureSafe?Mint:warning?Coral:model.HeatTrial?Paper:Gold;
            action.text=state==0?"打开盖板":state==7?"开盖中":state==4?"锁止中":state==5?"已锁止":
                state==3?"合盖锁止":state==2?(model.ThermalWrongTrial?"反向修正":"换热中"):"等待调温";
            caption.color=warning?Coral:model.TemperatureSafe?Mint:model.ThermalHelpUsed?Ice:Gold;
            if (state==5) caption.text="驱动舱已锁止";
            else if (state==4) caption.text="检查锁扣位置";
            else if (state==7) caption.text="正在打开驱动舱";
            else if (state==0) caption.text="打开盖板后观察温度与翼面状态";
            else if (state==3) caption.text="温度达标，可以合盖锁止";
            else if (state==2 && !model.ThermalWrongTrial) caption.text="辐射换热中 · 温度趋向安全区";
            else if (model.ThermalHelpUsed || model.Guided)
                caption.text=model.ApparatusTemperature>26?"求助指引：按「展开」增大辐射散热":"求助指引：按「收拢」减少热量流失";
            else if (state==2 && model.ThermalWrongTrial)
                caption.text=model.ApparatusTemperature>26?"温度继续升高 ↑ · 立即按反向修正":"温度继续下降 ↓ · 立即按反向修正";
            else if (state==6)
                caption.text=wrongWay?(model.ApparatusTemperature>26?"温度已偏高，继续收拢将更热":"温度已偏低，继续展开将更冷"):"未进入安全温区，禁止锁止";
            else if (model.ThermalMistakes>0)
                caption.text=model.ApparatusTemperature>26?"偏离安全区：收拢会阻断散热，温度上升":"偏离安全区：展开会加剧散热，温度下降";
            else
            {
                string louver=model.LouversOpen?"百叶展开":"百叶收拢";
                string trend=model.ApparatusTemperature>26?"偏热 ↑":"偏冷 ↓";
                caption.text=$"状态 {trend} · {louver} · 请自主判断";
            }
            if (helpCap)
            {
                bool showHelp=open && !model.TemperatureSafe && !stage.ThermalDone && !model.Guided;
                helpCap.transform.parent.gameObject.SetActive(showHelp);
                if(helpTarget) helpTarget.gameObject.SetActive(showHelp);
                if (showHelp)
                {
                    FlightPanel.Skin(helpCap,model.ThermalHelpUsed?FlightPanel.Blue:FlightPanel.Key,2.0f);
                    helpLabel.text=model.ThermalHelpUsed?"已提示":"提示";
                    helpLabel.color=model.ThermalHelpUsed?Paper:Ice;
                }
            }
            for(int i=0;i<2;i++)
            {
                bool activeChoice=open && (model.HeatTrial || model.HeatMeasured) && model.LouversOpen==(i==1);
                bool badChoice=activeChoice && model.ThermalWrongTrial;
                FlightPanel.Skin(keys[i],badChoice?FlightPanel.Well:activeChoice?FlightPanel.Active:FlightPanel.Key,1.76f);
                labels[i].color=symbols[i].color=badChoice?Coral:activeChoice?Ink:open?Paper:Muted;
            }
        }
    }
}
