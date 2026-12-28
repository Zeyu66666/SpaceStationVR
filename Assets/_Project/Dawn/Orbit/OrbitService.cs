using SpaceStationVR.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.UI;
using TMPro;
using static SpaceStationVR.Dawn.OrbitView;

namespace SpaceStationVR.Dawn
{
    // The panel handle drives the same hinge, lock ring or sensor as the accessible
    // red button. Only the end stop submits the operation to the station.
    public sealed class OrbitService : MonoBehaviour
    {
        StationOps.StationView station;
        OrbitShift shift;
        Transform eye;
        RectTransform handle, bed, pointer;
        TMP_Text meter, braceLabel;
        XRSimpleInteractable brace;
        IXRInteractor braceTriggerHand;
        bool held;
        bool latchLock;
        Vector2 lockedPoint;
        bool lockedPointer;
        Image cap, fill;
        IXRInteractor hand;
        bool dragByTrigger;
        Vector2 origin;
        float start, progress;
        bool dragging;
        int index;
        public Transform Handle=>handle;
        public float Travel=>progress;
        public bool Locked => latchLock;
        public static bool PointerCaptured {get;private set;}
        static bool IsVR => Application.platform == RuntimePlatform.Android || UnityEngine.XR.XRSettings.isDeviceActive;

        public void ToggleBraceLock()
        {
            if (!CanDrive) return;
            latchLock = !latchLock;
        }

        static bool ReachAllows(IXRInteractor source, Transform target)
        {
            if (source == null || target == null) return true;
            var col = target.GetComponentInChildren<Collider>();
            if (col == null) return true;
            return source is XRRayInteractor ray
                ? PhysicalReach.CanReach(ray.transform, col, OrbitConsole.ConsoleRayReach) && !PhysicalReach.BlockedByWall(ray.transform, col)
                : PhysicalReach.HandCanReach(source.transform, col);
        }
        static readonly string[] titles={"母线合闸","滤芯锁环","探头接线"};
        static readonly string[] actions={"向上推到绿线","顺时针旋到绿点","向右推入接口"};

        public static OrbitService Install(StationOps.StationView st,OrbitShift model,Transform head)
        {
            var root=Rect(st.panel.transform,"Service",0,-6,652,162,-3);
            var tool=root.gameObject.AddComponent<OrbitService>();
            tool.station=st; tool.index=st.index; tool.shift=model; tool.eye=head;
            tool.Build();
            root.gameObject.SetActive(false);
            return tool;
        }

        void Build()
        {
            var c=transform;
            bed=Rect(c,"Track",-177,0,260,160);
            FlightPanel.Panel(bed,"Housing",0,0,264,157,FlightPanel.Well,2);
            Box(c,"Rule",-27,0,2,126,Muted);
            Text(c,"Title",titles[index],143,48,303,43,31,Paper,TextAlignmentOptions.Center);
            meter=Text(c,"Travel","",143,4,303,42,28,Ice,TextAlignmentOptions.Center);
            Box(c,"Scale",143,-37,274,10,Tile);
            fill=Box(c,"Stroke",6,-37,274,10,Mint);
            fill.rectTransform.pivot=new Vector2(0,.5f);
            // A second controller can hold the detent while the first hand
            // repositions. Z provides that same action for a single mouse.
            var latch=Rect(c,"HoldTravel",143,-61,292,40,-6);
            FlightPanel.Panel(latch,"Brake",0,0,292,39,FlightPanel.Blue);
            braceLabel=Text(latch,"Assist","按住 Z 防回弹",0,0,278,37,22,Paper,TextAlignmentOptions.Center);
            latch.gameObject.layer=station.restart.gameObject.layer;
            latch.gameObject.AddComponent<BoxCollider>().size=new Vector3(290,53,32);
            brace=latch.gameObject.AddComponent<XRSimpleInteractable>();
            brace.interactionLayers=station.restart.interactionLayers;
            ReachGate.EnsureOn(brace, OrbitConsole.ConsoleRayReach);
            brace.activated.AddListener(e => { if (e.interactorObject != null && ReachAllows(e.interactorObject, brace.transform)) braceTriggerHand = e.interactorObject; });
            brace.deactivated.AddListener(e => { if (e.interactorObject == braceTriggerHand) braceTriggerHand = null; });
            if(IsVR) braceLabel.text="另一只手按住防回弹";
            if(index==1)
            {
                var hub=Rect(bed,"Dial",0,0,140,140).gameObject.AddComponent<OrbitSchematic>();
                hub.station=3;
                hub.raycastTarget=false;
                for(int j=0;j<=9;j++)
                {
                    var tick=Rect(bed,"Tick",0,0,1,1);
                    tick.localRotation=Quaternion.Euler(0,0,45-10*j);
                    Box(tick,"Notch",0,70,7,j%3==0?16:9,j==9?Mint:Sky);
                }
                Text(bed,"Stop","锁紧",93,0,70,36,23,Mint,TextAlignmentOptions.Center);
            }
            else if(index==0)
            {
                Box(bed,"Guide",0,0,29,117,Ink);
                for(int j=-2;j<=2;j++) Box(bed,"Tick",0,j*24,154,4,j==2?Mint:Tile);
                Text(bed,"Stop","合",95,47,42,40,25,Mint);
                Text(bed,"Rest","断",95,-46,42,40,25,Sky);
            }
            else
            {
                Box(bed,"Guide",0,0,208,30,Ink);
                Box(bed,"Port",88,0,40,80,Mint);
                Box(bed,"Socket",84,0,34,67,Ink);
                for(int j=-1;j<=1;j++) Box(bed,"Contact",86,j*18,26,5,Gold);
            }
            handle=Rect(bed,"ServiceGrip_"+station.id,0,0,94,72,-9);
            cap=FlightPanel.Panel(handle,"Grip",0,0,index==0?118:75,index==0?48:64,FlightPanel.Active,1.8f);
            for(int j=-1;j<=1;j++) Box(handle,"Rib",j*12,0,4,28,Ink);
            if(index==1)
            {
                var needle=Box(bed,"Needle",0,0,9,56,Gold);
                needle.rectTransform.pivot=new Vector2(.5f,0);
                needle.rectTransform.SetSiblingIndex(handle.GetSiblingIndex());
                pointer=needle.rectTransform;
                cap.rectTransform.sizeDelta=new Vector2(62,44);
            }
            var go=handle.gameObject;
            go.layer=station.restart.gameObject.layer;
            go.AddComponent<BoxCollider>().size=new Vector3(index==0?138:100,84,42);
            var input=go.AddComponent<XRSimpleInteractable>();
            input.interactionLayers=station.restart.interactionLayers;
            ReachGate.EnsureOn(input, OrbitConsole.ConsoleRayReach);
            input.selectEntered.AddListener(e=>Begin(e.interactorObject, false));
            input.selectExited.AddListener(e=>{ if(!dragByTrigger && e.interactorObject==hand) End(); });
            input.activated.AddListener(e=>Begin(e.interactorObject, e.interactorObject!=null));
            input.deactivated.AddListener(e=>{ if(dragByTrigger && e.interactorObject==hand) End(); });
            Show(0);
        }

        Vector2 Path(float t)
        {
            if(index==0) return new Vector2(0,Mathf.Lerp(-48,48,t));
            if(index==1) return Quaternion.Euler(0,0,45-90*t)*new Vector3(0,54,0);
            return new Vector2(Mathf.Lerp(-84,60,t),0);
        }

        bool Position(out Vector2 value)
        {
            value=default;
            Ray ray;
            if(hand is XRRayInteractor beam)
                ray=new Ray(beam.rayOriginTransform.position,beam.rayOriginTransform.forward);
            else if(hand!=null)
            {
                value=bed.InverseTransformPoint(hand.transform.position);
                return true;
            }
            else
            {
                if(Mouse.current==null || !Camera.main) return false;
                ray=Camera.main.ScreenPointToRay(lockedPointer?lockedPoint:Mouse.current.position.ReadValue());
            }
            if(!new Plane(bed.forward,bed.position).Raycast(ray,out float distance)) return false;
            value=bed.InverseTransformPoint(ray.GetPoint(distance));
            return true;
        }

        void Begin(IXRInteractor source, bool byTrigger)
        {
            if(OrbitMenu.Blocked || dragging || !CanDrive) return;
            if(!ReachAllows(source, handle))
            {
                station.console?.Notify("距离过远，请靠近操作台", 2.0f);
                DawnAudio.PlayAt("warn", handle.position, .28f);
                return;
            }
            lockedPointer=source==null && Cursor.lockState==CursorLockMode.Locked;
            if(lockedPointer) lockedPoint=new Vector2(Screen.width,Screen.height)*.5f;
            hand=source;
            dragByTrigger=byTrigger;
            if(!Position(out origin)){ hand=null; dragByTrigger=false; return; }
            dragging=true;
            if(source==null) PointerCaptured=true;
            start=progress;
            cap.color=Mint;
            DawnAudio.PlayAt("ratchet",handle.position,.24f);
        }

        void End()
        {
            if(dragging && hand==null) PointerCaptured=false;
            dragging=false;
            dragByTrigger=false;
            hand=null;
            if(cap) cap.color=Color.white;
        }

        bool CanDrive=>station.console && station.console.CanTune && shift.Ready(index) && !station.extra.animating;
        void OnDisable()
        {
            End();
            latchLock=false;
            braceTriggerHand=null;
            if(station!=null && station.extra!=null && !station.extra.animating && !station.extra.done)
                StationOps.PoseMechanism(station.extra,0);
            if(handle) Show(0);
        }

        void Show(float t)
        {
            progress=t;
            handle.anchoredPosition=Path(t);
            if(index==1) pointer.localRotation=handle.localRotation=Quaternion.Euler(0,0,45-90*t);
            fill.rectTransform.sizeDelta=new Vector2(t*274,10);
            meter.text=actions[index]+"  "+(index==1?Mathf.RoundToInt(54*t)+"°":Mathf.RoundToInt(100*t)+"%");
        }

        void Update()
        {
            if(!CanDrive){End(); latchLock=false; braceTriggerHand=null; return;}
            bool cancel=OrbitMenu.Blocked || !eye || (eye.position-handle.position).sqrMagnitude>2.4f;
            if(dragging && dragByTrigger && hand is XRBaseControllerInteractor ci &&
                (ci.xrController==null || !ci.xrController.activateInteractionState.active))
                End();
            if(braceTriggerHand is XRBaseControllerInteractor bci &&
                (bci.xrController==null || !bci.xrController.activateInteractionState.active))
                braceTriggerHand=null;
            if(cancel || dragging && hand==null && (Mouse.current==null || !Mouse.current.leftButton.isPressed)) End();
            bool braced=!cancel && (latchLock || brace.isSelected || braceTriggerHand!=null || Keyboard.current!=null && Keyboard.current.zKey.isPressed);
            if(braced!=held)
            {
                held=braced;
                braceLabel.text=held?(latchLock?"已锁防回弹 · 可换手":"保持位置 · 可换手"):IsVR?"另一只手按住防回弹":"按住 Z 防回弹";
                braceLabel.color=held?Mint:Paper;
            }
            if(!dragging && (held || progress<=0)) return;
            if(dragging && lockedPointer) lockedPoint+=Mouse.current.delta.ReadValue();
            float t=Mathf.MoveTowards(progress,0,Time.deltaTime*3);
            if(dragging && Position(out Vector2 position))
            {
                Vector2 point=Path(start)+position-origin;
                if(index==0) t=Mathf.InverseLerp(-48,48,point.y);
                else if(index==1)
                {
                    // Travel through the upper arc, not across the centre.
                    t=point.y<6 || point.magnitude<26?progress:
                        Mathf.InverseLerp(-45,45,Mathf.Atan2(point.x,point.y)*Mathf.Rad2Deg);
                }
                else t=Mathf.InverseLerp(-84,60,point.x);
            }
            if(dragging && Mathf.FloorToInt(t*5)>Mathf.FloorToInt(progress*5))
                DawnAudio.PlayAt("ratchet",handle.position,.16f,.85f+t*.25f);
            if(!Mathf.Approximately(t,progress)) Show(t);
            StationOps.PoseMechanism(station.extra,t);
            if(!dragging || t<.96f) return;
            End();
            latchLock=false;
            braceTriggerHand=null;
            StationOps.Instance.HandleExtraActivated(station,"manual");
        }
    }
}
