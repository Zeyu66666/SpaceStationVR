using SpaceStationVR.EVA;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using static SpaceStationVR.Dawn.OrbitView;
using static SpaceStationVR.Dawn.FlightHardware;

namespace SpaceStationVR.Dawn
{
    // One manipulator, two mutually exclusive jobs. An EVA ride owns the foot platform.
    // Freight uses the same end effector but never commands an astronaut or a tracked device.
    [DefaultExecutionOrder(1060)]
    public sealed class OrbitPayload : MonoBehaviour
    {
        enum Step { Parked, Approach, Grapple, Lift, Steering, Feed, Capture, Release, Retract, Unwind, Lower, Return }
        Step step;
        OrbitTruss truss;
        OrbitShift model;
        EVARoboticArmRide ride;
        EVAAudioAtmosphere comms;
        EVAStage4Controller stage;
        Transform head,pendant,screen,load,tray,receiver,sight,post,shoe;
        Vector3 shoeSeat;
        float support=1f;
        MeshFilter pointer;
        Mesh search,aligned;
        readonly Transform[] keys=new Transform[5], dogs=new Transform[2];
        readonly SkinnedMeshRenderer[] jaws=new SkinnedMeshRenderer[3];
        readonly Image[] tops=new Image[5];
        readonly TMP_Text[] labels=new TMP_Text[5];
        TMP_Text title,readout,target,lockedStatus,lockedAction;
        RectTransform lockedPlate;
        bool displayingControls;
        AudioClip driveSound,catchSound;
        float phase,settle,yaw,pitch,stroke,commandAt;
        bool cancel,gripped,finished;
        int track=-1,shown=-1;
        Vector3 offset;
        static readonly Vector3 Axis=Quaternion.AngleAxis(7,Vector3.right)*Vector3.back;
        static readonly Quaternion Attitude=Quaternion.LookRotation(Axis,Vector3.up);
        static readonly Vector3 Pick=new Vector3(3.16f,4.18f,-3.62f);
        static readonly Vector3 Lift=Vector3.up*.174f;
        const float Feed=1.95f, Tolerance=.025f, AngleLimit=5, Dwell=.30f;
        public const float FreightRayReach = 1.65f;
        public int GoalA {get;private set;}
        public int GoalB {get;private set;}
        public int JointA {get;private set;}
        public int JointB {get;private set;}
        public bool Delivered => finished;
        public bool Busy => step!=Step.Parked;
        public bool Steering => step==Step.Steering;
        public bool Inserting => step==Step.Feed || step==Step.Capture;
        public bool Held => gripped && load && load.parent==truss.End;
        public bool Caught => finished && load && load.parent==receiver;
        public Transform Console => pendant;
        internal MeshFilter PanelFace {get;private set;}
        public Transform Case => load;
        public Transform Receiver => receiver;
        public float Error => Vector3.Distance(load.position,receiver.position);
        public float Misalignment => Quaternion.Angle(load.rotation,receiver.rotation);
        public float HoldSeconds {get;private set;}
        public bool OnAxis => Laser && pointer.sharedMesh==aligned;
        public bool Laser => sight && sight.gameObject.activeInHierarchy;
        public Transform Key(int k)=>keys[k];
        public float Claw(int k)=>jaws[k].GetBlendShapeWeight(0);
        public bool Locked => Caught && Quaternion.Angle(dogs[0].localRotation,Quaternion.identity)<.5f;
        public bool Settled => Mathf.Abs(yaw-JointA)<.01f && Mathf.Abs(pitch-JointB)<.01f;

        public void Install(EVAStage4Controller controller,StationMissionManager mission,EVARoboticArmRide arm,OrbitTruss links)
        {
            stage=controller;
            model=mission.Shift;
            ride=arm;
            head=Camera.main.transform;
            comms=arm.GetComponent<EVAAudioAtmosphere>();
            truss=links;
            if(!truss.Connected || !Prepare("Freight"))
            {
                Debug.LogError("[Orbit] Freight exchange kit or manipulator unavailable");
                enabled=false;
                return;
            }
            foreach(var skin in links.End.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                for(int i=0;i<3;i++) if(skin.name=="Arm_Jaw_"+i && skin.sharedMesh.blendShapeCount!=0) jaws[i]=skin;
            if(!jaws[0] || !jaws[1] || !jaws[2])
            {
                Debug.LogError("[Orbit] All three grapple jaws must be present");
                enabled=false;
                return;
            }
            ride.Freight=this;
            driveSound=DawnAudio.Get("ratchet");
            catchSound=DawnAudio.Get("relay");
            // Original clamp pivot is 239 mm outboard. The captive pin spans 313–487 mm.
            offset=jaws[0].transform.position-truss.WristHome+Axis*.78f;
            load=Part("RmsCase",transform,Vector3.zero,false);
            tray=Part("RmsTray",transform,Vector3.zero,false);
            tray.SetPositionAndRotation(Pick+offset,Attitude);
            receiver=Part("RmsSocket",transform,Vector3.zero,false);
            for(int i=0;i<2;i++) dogs[i]=Part("RmsLatch",receiver,new Vector3(0,i==0?.332f:-.332f,.22f),false);
            sight=Part("RmsSight",transform,Vector3.zero,false);
            pointer=sight.GetComponent<MeshFilter>();
            aligned=pointer.sharedMesh;
            search=FlightHardware.MeshFor("RmsGuide");
            var beam=sight.GetComponent<MeshRenderer>();
            beam.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.receiveShadows=false;
            // The 08 rail, both bearings and the anchors all remain in station coordinates.
            Carrier(Part("RmsCarrier",transform,Vector3.zero,false),new Vector3(1.82f,2.43f,-4.82f),tray.TransformPoint(0,-.278f,0));
            post=Part("RmsCarrier",transform,Vector3.zero,false);
            // One hull jack carries the parked foot plate when the claw is in use.
            // It retracts during boarding and re-seats only after the tour has stopped.
            var jack=Part("RmsJack",transform,Vector3.zero,false);
            var vertical=Quaternion.LookRotation(Vector3.up,Vector3.forward);
            shoeSeat=stage.ArmTarget.position+new Vector3(-.265f,-.029f,0);
            jack.SetPositionAndRotation(shoeSeat-Vector3.up*.39f,vertical);
            shoe=Part("RmsShoe",transform,Vector3.zero,false);
            shoe.SetPositionAndRotation(shoeSeat,vertical);
            BuildPendant();
            ResetForShift();
        }

        static void Carrier(Transform part,Vector3 start,Vector3 end)
        {
            Vector3 dir=end-start;
            part.SetPositionAndRotation(start,Quaternion.LookRotation(dir,Vector3.forward));
            part.localScale=new Vector3(1,1,dir.magnitude);
        }

        void BuildPendant()
        {
            Vector3 seat=new Vector3(.931f,3.808f,-4.176f);
            pendant=Group("FreightStation",transform,seat,Quaternion.LookRotation(new Vector3(-.72f,.02f,-.37f),Vector3.up));
            PanelFace=Part("RmsBoard",pendant,Vector3.zero,false).GetComponent<MeshFilter>();
            var mount=Group("PendantLug",transform,new Vector3(1.30f,2.84f,-4.32f),Quaternion.identity);
            OrbitField.Support(pendant,mount,Vector3.forward*.155f);
            screen=DawnFonts.WorldCanvas(pendant,pendant.TransformPoint(0,0,.022f),pendant.rotation*Quaternion.Euler(0,180,0),418,246).transform;
            screen.name="RMS_Pendant";
            title=Text(screen,"Exchange","",0,91,393,46,28,Ice,TextAlignmentOptions.Center);
            Box(screen,"Rule",0,65,392,2,Tile);
            readout=Text(screen,"Angles","",85,33,235,38,25,Paper,TextAlignmentOptions.Center);
            target=Text(screen,"Berth","",85,-6,235,38,23,Gold,TextAlignmentOptions.Center);
            lockedPlate=Box(screen,"RestraintPlate",0,-16,384,146,Hex(0x08141E)).rectTransform;
            lockedPlate.GetComponent<Image>().raycastTarget=false;
            lockedStatus=Text(screen,"RestraintStatus","先锁止脚限位器",0,19,390,48,32,Gold,TextAlignmentOptions.Center);
            lockedAction=Text(screen,"RestraintAction","向旁边的「停靠锁止」面板对中",0,-47,388,49,23,Paper,TextAlignmentOptions.Center);
            lockedStatus.raycastTarget=lockedAction.raycastTarget=false;
            var template=stage.ArmTourControl.GetComponent<XRSimpleInteractable>();
            for(int k=0;k<5;k++)
            {
                int key=k;
                bool action=k==4;
                int w=action?153:90, h=action?65:72;
                var face=Rect(screen,"RMS_Key"+k,action?-127:(k-1.5f)*102,action?24:-78,w,h,-3);
                tops[k]=FlightPanel.Panel(face,"Key",0,0,w,h,FlightPanel.Key);
                labels[k]=Text(face,"Label",action?"夹取":(k<2?"肩":"肘")+(k%2==0?" −":" +"),0,0,w-6,h-4,28,Paper,TextAlignmentOptions.Center);
                var go=face.gameObject;
                go.layer=template.gameObject.layer;
                go.AddComponent<BoxCollider>().size=new Vector3(w,h,28);
                var pick=go.AddComponent<XRSimpleInteractable>();
                pick.interactionLayers=template.interactionLayers;
                ReachGate.EnsureOn(pick, FreightRayReach);
                pick.selectEntered.AddListener(e=>PressFromXR(key, e.interactorObject));
                pick.activated.AddListener(e=>{if(e.interactorObject==null || !pick.isSelected) PressFromXR(key, e.interactorObject);});
                keys[k]=face;
                FlightKey.Connect(face,face,w,h,.055f);
            }
        }

        void SetPendantControls(bool ready)
        {
            displayingControls=ready;
            readout.gameObject.SetActive(ready);
            target.gameObject.SetActive(ready);
            // In the locked-out state the status is visible but the five
            // interactables are not selectable by mouse, controller or ray.
            foreach(var key in keys) key.gameObject.SetActive(ready);
            lockedPlate.gameObject.SetActive(!ready);
            lockedStatus.gameObject.SetActive(!ready);
            lockedAction.gameObject.SetActive(!ready);
            if(!ready)
            {
                title.text="机械臂  /  货运";
                title.color=Ice;
            }
            shown=-1;
        }

        void SetTrack()
        {
            track=model.Variant;
            GoalA=track==0?10:track==1?20:15;
            GoalB=track==0?10:track==1?15:20;
            Pose(GoalA,GoalB,out _,out var wrist,out var spin);
            receiver.SetPositionAndRotation(wrist+Axis*Feed+spin*offset,spin*Attitude);
            Carrier(post,new Vector3(1.85f,2.38f,-5.48f),receiver.TransformPoint(0,-.298f,.381f));
            target.text=$"目标   {GoalA}°   /   {GoalB}°";
        }

        // The elbow rotates around the slewed shoulder's local X axis. The wrist carriage
        // holds the pin parallel to the socket and trims roll as the elbow folds.
        void Pose(float a,float b,out Vector3 elbow,out Vector3 wrist,out Quaternion spin)
        {
            var turn=Quaternion.AngleAxis(-a,Vector3.up);
            elbow=truss.Base+turn*(truss.ElbowHome-truss.Base);
            wrist=elbow+turn*(Quaternion.AngleAxis(b,Vector3.right)*(Pick+Lift-truss.ElbowHome));
            spin=Quaternion.AngleAxis(.75f*b-.50f*a,Axis);
        }

        public void ResetForShift()
        {
            if(!load) return;
            finished=false;
            HoldSeconds=0;
            support=1;
            if(shoe) shoe.position=shoeSeat;
            Stow();
            SetTrack();
            SetPendantControls(false);
            screen.gameObject.SetActive(false);
        }

        public void Stow()
        {
            if(!load) return;
            if(!finished)
            {
                load.SetParent(tray,false);
                load.localPosition=Vector3.zero;
                load.localRotation=Quaternion.identity;
            }
            if(Busy) {Jaw(0); truss.ParkCargo();}
            JointA=JointB=0;
            pitch=yaw=phase=stroke=settle=commandAt=0;
            gripped=cancel=false;
            step=Step.Parked;
            Dogs(finished?1:0);
            sight.gameObject.SetActive(false);
            shown=-1;
        }

        void Begin(Step next)
        {
            step=next;
            phase=settle=0;
            shown=-1;
        }

        void PressFromXR(int k, IXRInteractor source)
        {
            if(source!=null && k>=0 && k<keys.Length && keys[k])
            {
                var col=keys[k].GetComponentInChildren<Collider>();
                if(col!=null)
                {
                    bool ok=source is XRRayInteractor ray
                        ? PhysicalReach.CanReach(ray.transform, col, FreightRayReach)
                        : PhysicalReach.HandCanReach(source.transform, col);
                    if(!ok)
                    {
                        OrbitTraverse.Current?.Notify("靠近货运面板再操作");
                        DawnAudio.PlayAt("warn", keys[k].position, .26f);
                        return;
                    }
                }
            }
            Press(k);
        }

        void Press(int k)
        {
            if(!stage.CargoAvailable || !screen.gameObject.activeInHierarchy || Time.time<commandAt ||
                finished || cancel || ride.IsRiding) return;
            commandAt=Time.time+.12f;
            if(k==4)
            {
                if(!Busy && truss.AtHome && support>=1) {Jaw(0); Begin(Step.Approach);}
                else if(Busy && step<=Step.Steering) cancel=true;
                else return;
            }
            else
            {
                if(!Steering) return;
                if(k<2) JointA=Mathf.Clamp(JointA+(k==0?-5:5),0,25);
                else JointB=Mathf.Clamp(JointB+(k==2?-5:5),0,25);
                settle=0;
            }
            if(comms) comms.PlayToolContact(driveSound,.21f);
        }

        void Jaw(float t)
        {
            for(int j=0;j<3;j++) jaws[j].SetBlendShapeWeight(0,t*100);
        }

        void Dogs(float t)
        {
            for(int j=0;j<2;j++)
                dogs[j].localRotation=Quaternion.Euler((1-t)*70,0,j==0?0:180);
        }

        void Approach(float progress)
        {
            // Withdraw sideways under the boot plate, clear the stored box before
            // engaging its pin, then push along the journal with all fingers open.
            var clear=new Vector3(1.69f,3.49f,-3.32f);
            var before=Pick-Axis*.357f;
            Vector3 tip;
            if(progress<.38f)
            {
                float t=Mathf.SmoothStep(0,1,progress/.38f);
                // Pull the fingers inboard of the astronaut’s reach before translating past the pendant.
                tip=Vector3.Lerp(truss.WristHome,clear,t);
                tip.z=Mathf.Lerp(truss.WristHome.z,clear.z,Mathf.Clamp01(t*3.6f));
            }
            else if(progress<.82f)
            {
                float t=Mathf.SmoothStep(0,1,(progress-.38f)/.44f);
                tip=Vector3.Lerp(clear,before,t)+Vector3.back*(.14f*4*t*(1-t));
            }
            else tip=Vector3.Lerp(before,Pick,Mathf.SmoothStep(0,1,(progress-.82f)/.18f));
            truss.DriveCargo(truss.ElbowHome,tip,Quaternion.identity);
        }

        void Drive(float travel)
        {
            Pose(yaw,pitch,out var mid,out var wrist,out var spin);
            truss.DriveCargo(mid,wrist+Axis*travel,spin);
        }

        void Beam()
        {
            bool active=(Steering || step==Step.Feed) && !cancel;
            var start=load.TransformPoint(0,0,.302f);
            // Collimated boresight. An off-axis grapple must miss the target.
            // Amber marks the alignment pass. Green is reserved for in-tolerance feed.
            var toward=receiver.TransformPoint(0,0,.30f)-start;
            float distance=Vector3.Dot(toward,Axis);
            bool centered=Settled && (toward-Axis*distance).sqrMagnitude<Tolerance*Tolerance &&
                Misalignment<AngleLimit && (step==Step.Feed || Mathf.Abs(distance-Feed)<Tolerance);
            active &= distance>.055f;
            if(sight.gameObject.activeSelf!=active) sight.gameObject.SetActive(active);
            if(!active) return;
            var desired=centered?aligned:search;
            if(pointer.sharedMesh!=desired) pointer.sharedMesh=desired;
            sight.SetPositionAndRotation(start,Attitude);
            sight.localScale=new Vector3(1,1,distance);
        }

        bool Advance(float dt,float seconds,out float value)
        {
            phase=Mathf.Min(1,phase+dt/seconds);
            value=Mathf.SmoothStep(0,1,phase);
            return phase>=1;
        }

        void Cycle(float dt)
        {
            bool ended;
            float t;
            if(cancel && step==Step.Approach)
            {
                float progress=phase;
                Begin(Step.Return);
                phase=1-progress;
            }
            if(cancel && step==Step.Grapple)
            {
                float progress=phase;
                Begin(Step.Release);
                phase=1-progress;
            }
            switch(step)
            {
                case Step.Approach:
                    ended=Advance(dt,2.75f,out _);
                    Approach(phase);
                    if(ended) Begin(Step.Grapple);
                    break;
                case Step.Grapple:
                    ended=Advance(dt,.42f,out t);
                    Jaw(t);
                    if(!ended) break;
                    load.SetParent(truss.End,true);
                    gripped=true;
                    if(comms) comms.PlayToolContact(catchSound,.52f);
                    Begin(Step.Lift);
                    break;
                case Step.Lift:
                    ended=Advance(dt,.43f,out t);
                    truss.DriveCargo(truss.ElbowHome,Pick+Lift*t,Quaternion.identity);
                    if(ended) Begin(Step.Steering);
                    break;
                case Step.Steering:
                    if(cancel) {Begin(Step.Unwind);break;}
                    yaw=Mathf.MoveTowards(yaw,JointA,dt*19f);
                    pitch=Mathf.MoveTowards(pitch,JointB,dt*23f);
                    Drive(0);
                    bool aligned=Settled && (receiver.position-load.position-Axis*Feed).sqrMagnitude<Tolerance*Tolerance && Misalignment<AngleLimit;
                    settle=aligned?settle+dt:0;
                    if(settle>=Dwell) Begin(Step.Feed);
                    break;
                case Step.Feed:
                    ended=Advance(dt,1.52f,out t);
                    stroke=t*Feed;
                    Drive(stroke);
                    if(ended) Begin(Step.Capture);
                    break;
                case Step.Capture:
                    if(Error>Tolerance || Misalignment>AngleLimit)
                    {
                        Dogs(0);
                        cancel=true;
                        Begin(Step.Retract);
                        break;
                    }
                    ended=Advance(dt,Dwell,out t);
                    settle+=dt;
                    Dogs(t);
                    if(!ended || settle<Dwell) break;
                    HoldSeconds=settle;
                    load.SetParent(receiver,true);
                    finished=true;
                    model.SetCargoDelivered(true);
                    gripped=false;
                    if(comms) {comms.PlayBoneConductionTap(); comms.PlayToolContact(catchSound,.77f);}
                    Begin(Step.Release);
                    break;
                case Step.Release:
                    ended=Advance(dt,.39f,out t);
                    Jaw(1-t);
                    if(ended) Begin(finished?Step.Retract:Step.Return);
                    break;
                case Step.Retract:
                    ended=Advance(dt,1.26f,out t);
                    stroke=Feed*(1-t);
                    Drive(stroke);
                    if(ended) Begin(Step.Unwind);
                    break;
                case Step.Unwind:
                    yaw=Mathf.MoveTowards(yaw,0,dt*19f);
                    pitch=Mathf.MoveTowards(pitch,0,dt*23f);
                    Drive(0);
                    if(yaw==0 && pitch==0) Begin(Step.Lower);
                    break;
                case Step.Lower:
                    ended=Advance(dt,.43f,out t);
                    truss.DriveCargo(truss.ElbowHome,Pick+Lift*(1-t),Quaternion.identity);
                    if(!ended) break;
                    if(!finished)
                    {
                        load.SetParent(tray,true);
                        gripped=false;
                    }
                    Begin(finished?Step.Return:Step.Release);
                    break;
                case Step.Return:
                    ended=Advance(dt,2.62f,out _);
                    Approach(1-phase);
                    if(ended) Stow();
                    break;
            }
            Beam();
        }

        internal float FaceOperator()
        {
            Vector3 to=head.position-pendant.position;
            float distance=to.sqrMagnitude;
            if(distance<10.24f && distance>.01f)
                pendant.rotation=Quaternion.LookRotation(to,Vector3.up);
            return distance;
        }

        void LateUpdate()
        {
            if(!load || !stage || !head) return;
            if(track!=model.Variant) ResetForShift();
            float distance=FaceOperator();
            bool visible=stage.CargoPanelInEVA && !ride.IsRiding && !stage.ReturnPromptOpen && distance<2.56f;
            if(screen.gameObject.activeSelf!=visible) screen.gameObject.SetActive(visible);
            if(visible && displayingControls!=stage.ArmLocked) SetPendantControls(stage.ArmLocked);
            if(OrbitMenu.Blocked || Time.deltaTime<=0) return;
            float seated=Mathf.MoveTowards(support,ride.IsRiding?0:1,Time.deltaTime*3);
            if(seated!=support)
            {
                support=seated;
                shoe.position=shoeSeat-Vector3.up*(.126f*(1-support));
            }
            if(Busy)
            {
                if(distance>4f && step<=Step.Steering) cancel=true;
                Cycle(Mathf.Min(Time.deltaTime,.05f));
            }
            if(!visible || !displayingControls) return;
            int value=(OnAxis?20000000:0)+(int)step*1000000+JointA*10000+JointB*100+(cancel?10:0)+(finished?2:0)+(Settled?1:0);
            if(shown==value) return;
            shown=value;
            title.text=finished?(Busy?"货箱已锁止  /  回程":"货箱已锁止  /  可登乘"):
                !Busy?"机械臂  /  货运 "+(track+1):cancel?"复位  /  货箱回架":Steering?(OnAxis?"对准  /  保持":"调肩肘  /  每格 5°"):
                Inserting?"正在对接  /  锁止":"夹取货箱  /  请稍候";
            title.color=finished?Mint:Ice;
            labels[4].text=finished?"已交接":!Busy?"夹取":cancel?"回程":step<=Step.Steering?"复位":"对接中";
            readout.text=finished?$"肩 {GoalA}°    肘 {GoalB}°":$"肩 {JointA}°    肘 {JointB}°";
            readout.color=finished?Mint:Paper;
            for(int j=0;j<5;j++)
            {
                bool hot=j==4?!finished && !cancel && step<=Step.Steering:Steering && !cancel;
                bool primary=hot && j==4 && !Busy;
                FlightPanel.Skin(tops[j],primary?FlightPanel.Active:hot?FlightPanel.Blue:FlightPanel.Key,1.68f);
                tops[j].color=hot?Color.white:Hex(0x869DAF);
                labels[j].color=primary?Ink:hot?Paper:Sky;
            }
        }
    }
}
