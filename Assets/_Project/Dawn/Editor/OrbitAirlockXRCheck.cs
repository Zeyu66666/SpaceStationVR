using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SpaceStationVR.EVA;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Dawn.EditorTools
{
    // MainStation-specific repro: actual XRI rays and action dispatch, with one
    // synthetic controller state at a time. No running headset or playthrough.
    public static class OrbitAirlockXRCheck
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        const string Session="Orbit.AirlockXRCheck";
        static double deadline;
        static int pass,fail;
        static bool opened,runningFlight;
        static bool R13=>Environment.GetCommandLineArgs().Contains("-orbitAirlockR13");
        static bool Baseline=>Environment.GetCommandLineArgs().Contains("-orbitAirlockBaseline");
        static void Say(string line)=>Debug.Log("[AirlockXR] "+line);
        static T Get<T>(object item,string name)=>(T)item.GetType().GetField(name,Private).GetValue(item);
        static object Call(object item,string name,params object[] args)=>item.GetType().GetMethod(name,Private).Invoke(item,args);
        static T Find<T>() where T:UnityEngine.Object=>UnityEngine.Object.FindObjectOfType<T>();
        static void Check(bool value,string label)
        {
            Say((value?"PASS ":"MISS ")+label);
            if(value)pass++;else fail++;
        }
        public static void Run()
        {
            if(!Application.isBatchMode) throw new InvalidOperationException("Use Unity batchmode");
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
            SessionState.SetBool(Session,true);
            Init();
            EditorApplication.isPlaying=true;
        }
        [InitializeOnLoadMethod]
        static void Init()
        {
            if(!SessionState.GetBool(Session,false))return;
            deadline=EditorApplication.timeSinceStartup+75;
            pass=fail=0;opened=runningFlight=false;
            EditorApplication.update-=Tick;
            EditorApplication.update+=Tick;
        }
        static void Finish(int status)
        {
            SessionState.EraseBool(Session);
            EditorApplication.update-=Tick;
            EditorApplication.Exit(status);
        }
        static XRRayInteractor Hand(string name)
        {
            var rig=GameObject.Find("VR_Player_Rig");
            var ctl=rig.GetComponentsInChildren<ActionBasedController>(true).Single(c=>c.name==name+" Controller");
            ctl.gameObject.SetActive(true);
            var ray=ctl.GetComponentsInChildren<XRRayInteractor>(true).Single(r=>r.name=="Ray Interactor");
            ray.gameObject.SetActive(true);
            ray.enabled=true;
            return ray;
        }
        static bool Aim(XRRayInteractor ray,XRBaseInteractable target,Vector3 point,Vector3 start)
        {
            var delta=point-start;
            var rotation=Quaternion.LookRotation(delta);
            ray.transform.SetPositionAndRotation(start,rotation);
            ray.rayOriginTransform.SetPositionAndRotation(start,rotation);
            Physics.SyncTransforms();
            typeof(XRRayInteractor).GetField("m_SamplePointsFrameUpdated",Private).SetValue(ray,-1);
            ray.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            var valid=new List<IXRInteractable>();
            ray.GetValidTargets(valid);
            bool found=ray.TryGetCurrent3DRaycastHit(out var hit);
            var manager=ray.interactionManager;
            IXRInteractable owner=null;
            if(found) manager.TryGetInteractableForCollider(hit.collider,out owner);
            Say($"{ray.xrController.name} aim {target.name} at {point:F3} from {start:F3}, raw={hit.collider?.name}, owner={owner?.transform.name}, candidates={string.Join(",",valid.Select(v=>v.transform.name))}");
            return ReferenceEquals(owner,target) && valid.Count>0 && ReferenceEquals(valid[0],target);
        }
        static bool Press(XRRayInteractor hand,XRRayInteractor inactive,XRBaseInteractable target)
        {
            var manager=hand.interactionManager;
            if(!manager.IsHoverPossible(hand,target))return false;
            bool created=!hand.IsHovering(target);
            if(created)manager.HoverEnter((IXRHoverInteractor)hand,(IXRHoverInteractable)target);
            void Trigger(XRBaseController c,bool active)
            {
                var state=c.currentControllerState;
                state.activateInteractionState.SetFrameState(active);
                typeof(XRBaseController).GetMethod("ApplyControllerState",Private).Invoke(c,
                    new object[]{XRInteractionUpdateOrder.UpdatePhase.Dynamic,state});
            }
            Trigger(hand.xrController,false);
            Trigger(inactive.xrController,false);
            Trigger(hand.xrController,true);
            bool native=hand.shouldActivate && !inactive.shouldActivate && !hand.hasSelection;
            hand.ProcessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            Trigger(hand.xrController,false);
            if(created && hand.IsHovering(target))manager.HoverExit((IXRHoverInteractor)hand,(IXRHoverInteractable)target);
            return native;
        }
        internal static bool PressControl(Transform control,Vector3 aim,Vector3 origin,bool right)
        {
            var target=control?control.GetComponent<XRBaseInteractable>():null;
            if(!target || !target.isActiveAndEnabled) return false;
            var hand=Hand(right?"Right":"Left");
            var other=Hand(right?"Left":"Right");
            return Aim(hand,target,aim,origin) && Press(hand,other,target);
        }

        internal static Vector3 CuePoint(Transform cue,Vector2 edge)
        {
            var box=cue.GetComponent<BoxCollider>();
            // The runtime box includes 10/9 mm margins around the visible plate.
            return cue.TransformPoint(new Vector3(edge.x*(box.size.x*.5f-.010f),
                edge.y*(box.size.y*.5f-.009f),.019f));
        }

        static void HelmetCueCases(EVAAirlockSequence air,EVASuitController suit,XRRayInteractor left,XRRayInteractor right)
        {
            var cue=air.HelmetWearControl;
            if(!cue){Check(false,"visible helmet control exists");return;}
            var target=cue.GetComponent<XRBaseInteractable>();
            suit.UnequipAll();
            Call(air,"RefreshDeviceCues");
            Check(!target.isActiveAndEnabled,"helmet cue does not supersede suit-before-helmet order");
            foreach(var hand in new[]{left,right})
            {
                var other=hand==left?right:left;
                suit.UnequipAll();
                Call(suit,"ApplySuitEquipped");
                Call(air,"RefreshDeviceCues");
                float side=hand==left?-1f:1f;
                foreach(var probe in new[]{
                    (edge:new Vector2(0,0),distance:.45f,lateral:0f,vertical:0f),
                    (edge:new Vector2(-.92f,-.86f),distance:.56f,lateral:-.23f,vertical:.15f),
                    (edge:new Vector2(.92f,.83f),distance:.66f,lateral:.30f,vertical:-.12f),
                    (edge:new Vector2(.85f,-.86f),distance:.77f,lateral:.16f,vertical:.13f)})
                {
                    Vector3 point=CuePoint(cue,probe.edge);
                    Vector3 origin=point-cue.forward*probe.distance+cue.right*(probe.lateral*side)+cue.up*probe.vertical;
                    Check(Aim(hand,target,point,origin),$"{hand.xrController.name} helmet cue visible {probe.edge} at {Vector3.Distance(point,origin):F2}m");
                }
                var center=CuePoint(cue,Vector2.zero);
                bool aimed=Aim(hand,target,center,center-cue.forward*1.28f);
                Check(aimed && Press(hand,other,target) && !suit.IsHelmetOn && air.StatusBanner.Contains("靠近"),
                    hand.xrController.name+" helmet far press retains reach gate and feedback");
                var plateEdge=CuePoint(cue,new Vector2(side*.90f,-.75f));
                var from=plateEdge-cue.forward*.59f+cue.right*side*.28f-cue.up*.10f;
                Check(Aim(hand,target,plateEdge,from) && Press(hand,other,target) && suit.IsHelmetOn,
                    hand.xrController.name+" alone wears from an oblique visible edge");
                Check(!target.isActiveAndEnabled,"helmet cue collision disappears when already worn");
            }
            suit.UnequipAll();
        }

        static void ExitCueShot(Camera camera)
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-logFile");
            if(i<0 || i+1>=args.Length || args[i+1]=="-")return;
            string file=Path.ChangeExtension(args[i+1],"exit.png");
            if(File.Exists(file))return;
            var rt=RenderTexture.GetTemporary(960,540,24);
            var texture=new Texture2D(960,540,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            var target=camera.targetTexture;
            try
            {
                camera.targetTexture=rt;
                camera.Render();
                RenderTexture.active=rt;
                texture.ReadPixels(new Rect(0,0,960,540),0,0);
                texture.Apply();
                File.WriteAllBytes(file,texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=target;
                RenderTexture.active=previous;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(texture);
            }
        }

        static IEnumerator R13Climb(EVAAirlockSequence air,Transform rig,XRRayInteractor left,XRRayInteractor right)
        {
            float deadline=Time.time+17f;
            while(air.CurrentState==EVAAirlockState.Depressurizing && Time.time<deadline) yield return null;
            var exit=air.ExitCueControl;
            var t=GameObject.Find("EVA_Airlock_Ladder").transform;
            var ladder=t.GetComponent<XRBaseInteractable>();
            var plate=exit?exit.GetComponent<XRBaseInteractable>():null;
            Check(air.CurrentState==EVAAirlockState.DepressurizedIndoors && air.AirlockPressureKpa==0 &&
                plate && plate.isActiveAndEnabled && air.HatchTravel>.999f,"0 kPa, hatch open, visible exit input ready");
            if(!plate || !plate.isActiveAndEnabled || !ladder){Finish(1);yield break;}
            var eye=Camera.main.transform;
            rig.position+=new Vector3(0f,.27f,7.39f)-eye.position;
            yield return null;
            var centre=CuePoint(exit,Vector2.zero);
            var from=centre-exit.forward*.71f+exit.right*.17f;
            bool aiming=Aim(right,plate,centre,from);
            Check(aiming && Press(right,left,plate) && air.CurrentState==EVAAirlockState.DepressurizedIndoors &&
                air.StatusBanner.Contains("梯架"),"exit ray can hit but cannot launch climb from the tunnel");
            Check(plate.isActiveAndEnabled,"failed proximity does not hide the exit");
            rig.position+=new Vector3(.04f,.26f,8.69f)-eye.position;
            yield return null;
            var camera=Camera.main;
            var normalGaze=Quaternion.LookRotation(exit.position-eye.position,Vector3.up);
            float captionUp=Vector3.Dot(normalGaze*Vector3.up,exit.up);
            Check(captionUp>.85f,"exit caption upright from a normal below-hatch approach");
            var savedView=eye.rotation;
            eye.rotation=normalGaze;
            ExitCueShot(camera);
            eye.rotation=savedView;
            foreach(var hand in new[]{left,right})
            {
                float side=hand==left?-1f:1f;
                foreach(var shape in new[]{
                    (edge:new Vector2(0,0),d:.63f,x:0f,y:0f),
                    (edge:new Vector2(.92f,.85f),d:.81f,x:.29f,y:.14f),
                    (edge:new Vector2(-.91f,-.84f),d:.57f,x:-.27f,y:-.18f)})
                {
                    var aim=CuePoint(exit,shape.edge);
                    Check(Aim(hand,plate,aim,aim-exit.forward*shape.d+exit.right*shape.x*side+exit.up*shape.y),
                        $"{hand.xrController.name} exit plaque {shape.edge} at {shape.d:F2}m, natural height offsets");
                }
                for(int i=0;i<4;i++)
                {
                    var point=OrbitAirlock.Rung(i)+Vector3.right*side*(i%2==0?.378f:-.34f);
                    var origin=new Vector3(side*.19f,.30f+i*.08f,8.63f-i*.075f);
                    Check(Aim(hand,ladder,point,origin),$"{hand.xrController.name} visible rung {i+1} edge can hover");
                }
            }
            var rung=OrbitAirlock.Rung(3)+Vector3.right*.33f;
            var lowHand=new Vector3(.20f,.52f,8.44f);
            bool started=Aim(left,ladder,rung,lowHand) && Press(left,right,ladder);
            Check(started && air.CurrentState==EVAAirlockState.Transitioning,"left trigger alone on ladder starts actual climb");
            deadline=Time.time+12f;
            while(!air.IsOutside && Time.time<deadline) yield return null;
            var traverse=OrbitTraverse.Current;
            var tie=Find<EVASafetyTether>();
            var suit=Find<EVASuitController>();
            var jetSwitch=suit?Get<XRBaseInteractable>(suit,"jetpackSwitchInteractable"):null;
            var jetCol=jetSwitch?jetSwitch.GetComponentInChildren<Collider>(true):null;
            Check(air.IsOutside && traverse && traverse.Steps==3 && tie && tie.IsTetherActive,
                "outbound ladder three strokes and tether active after real interaction");
            Check(!jetSwitch || (jetSwitch.enabled && (!jetCol || jetCol.enabled)),
                "chest jetpack switch re-enables outside during EVA");
            Check(!plate.isActiveAndEnabled,"no invisible interior exit control in exterior scene");
            if(air.IsOutside)
            {
                var loco=Find<EVASpaceLocomotion>();
                var hud=Find<EVAWristAndHelmetHUD>();
                Check(loco && !loco.IsJetpackEnabled,"R17 EVA entry starts with jetpack disabled");
                if(hud)
                {
                    hud.RefreshWristControls();
                    Check(hud.CloseWristButtonPublic && hud.VrWristTogglePublic,"R17 wrist menu close button and VR toggle chip exist");
                    hud.SetWristRaised(true);
                    Check(hud.WristHudCanvasPublic && hud.WristHudCanvasPublic.activeSelf,"R17 wrist menu opens");
                    hud.CloseWristButtonPublic.onClick.Invoke();
                    Check(hud.WristHudCanvasPublic && !hud.WristHudCanvasPublic.activeSelf && !hud.WristRaised,"R17 wrist close button hides wrist menu");
                }
                if(loco && traverse)
                {
                    var spawnPos=rig.position;
                    loco.SetJetpackEnabled(true);
                    Check(loco.IsJetpackEnabled,"R17 jetpack toggles on when requested");
                    EVAHandrail reachRail=null;
                    Vector3 reachPoint=Vector3.zero;
                    float bestSq=float.MaxValue;
                    foreach(var r in UnityEngine.Object.FindObjectsOfType<EVAHandrail>())
                    {
                        if(!r || r.Role!=EVAHandrailRole.ExteriorHandrail || !r.Interactable) continue;
                        OrbitTraverse.Contact(r,out var pt,out _,out _);
                        if(Call(traverse,"ReachIssue",pt)!=null) continue;
                        float sq=(pt-eye.position).sqrMagnitude;
                        if(sq<bestSq){bestSq=sq;reachRail=r;reachPoint=pt;}
                    }
                    Check(reachRail!=null,"R17 reachable exterior handrail found from EVA spawn");
                    if(reachRail!=null)
                    {
                        var rCol=reachRail.GetComponent<Collider>();
                        var rAim=rCol?rCol.bounds.center:reachPoint;
                        var rHand=eye.position+eye.right*.14f-eye.up*.10f;
                        bool railHit=Aim(right,reachRail.Interactable,rAim,rHand) && Press(right,left,reachRail.Interactable);
                        Check(railHit && !loco.IsJetpackEnabled && (traverse.Moving || traverse.Seats>0),
                            "R17 XRI ray click on exterior handrail disengages jetpack and starts rail climb");
                        float railDeadline=Time.time+8f;
                        while(traverse.Moving && Time.time<railDeadline) yield return null;
                        Check(traverse.Seats>=1 && Vector3.Distance(rig.position,spawnPos)>.08f,
                            "R17 exterior handrail climb seats astronaut onto rail");
                        traverse.Cancel();
                        rig.position=spawnPos;
                        Physics.SyncTransforms();
                        yield return null;
                    }
                }
                var stage=Find<EVAStage4Controller>();
                var ring=UnityEngine.Object.FindObjectsOfType<EVAHandrail>().FirstOrDefault(r=>r.Role==EVAHandrailRole.AirlockReturn);
                Check(stage && ring && ring.Interactable,"real return target ready");
                if(stage && ring && ring.Interactable)
                {
                    var dockGate=stage.ArmDockControl?.GetComponent<ReachGate>();
                    var solarGate=stage.SolarAControl?.GetComponent<ReachGate>();
                    var cargoGate=stage.Freight?.Key(4)?.GetComponent<ReachGate>();
                    Check(dockGate && dockGate.MaxRayDistance>=OrbitTraverse.AssistedReach-.01f,
                        "R15 arm dock button ReachGate matches 08-rail assisted reach");
                    Check(solarGate && solarGate.MaxRayDistance>=1.64f,
                        "R15 solar console ReachGate matches EVA standing reach");
                    Check(cargoGate && cargoGate.MaxRayDistance>=OrbitPayload.FreightRayReach-.01f,
                        "R15 freight key ReachGate widened to 1.65m");
                    var target=ring.Interactable;
                    var ringBox=target.GetComponentInChildren<Collider>();
                    var hit=ringBox?ringBox.bounds.center:target.transform.position;
                    var hand=eye.position+eye.right*.14f-eye.up*.10f;
                    Check(Aim(right,target,hit,hand) && Press(right,left,target) &&
                        air.IsOutside && stage.ReturnPromptOpen &&
                        stage.ReturnPromptText.Contains("3"),"right XRI return requires early-return confirmation at 0/3");
                    if(stage.ReturnPromptOpen)
                    {
                        yield return null;
                        var now=stage.ReturnNowControl.GetComponent<XRBaseInteractable>();
                        var front=now.transform.position;
                        var leftHand=eye.position-eye.right*.10f-eye.up*.07f;
                        Check(Aim(left,now,front,leftHand) && Press(left,right,now) && !stage.ReturnPromptOpen,
                            "left XRI confirms early return without forcing mission completion");
                        deadline=Time.time+25f;
                        while(air.CurrentState!=EVAAirlockState.PressurizedIndoors && Time.time<deadline) yield return null;
                        Check(air.CurrentState==EVAAirlockState.PressurizedIndoors && traverse.ReturnSteps==3 &&
                            air.HatchTravel<.001f && air.AirlockPressureKpa>101f && !tie.IsTetherActive,
                            "native inputs complete the full airlock round trip, three descent strokes and repressurization");
                    }
                }
            }
            Say($"pass={pass} fail={fail}");
            Finish(fail==0?0:1);
        }

        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException(Session);
                if(runningFlight || !EditorApplication.isPlaying || Time.frameCount<20 || !PhaseBinder.Instance || !PhaseBinder.Instance.Ready ||
                    !OrbitMenu.Current) return;
                var air=Find<EVAAirlockSequence>();
                var suit=Find<EVASuitController>();
                var cockpit=Find<OrbitAirlock>();
                if(!air || !suit || !cockpit || !air.DepressurizeButtonTransform) return;
                if(!opened)
                {
                    typeof(OrbitMenu).GetField("openingEnabled",Private).SetValue(OrbitMenu.Current,false);
                    Call(OrbitMenu.Current,"Begin",true);
                    opened=true;
                    return;
                }
                if(OrbitMenu.Blocked) return;
                var rig=GameObject.Find("VR_Player_Rig");
                if(!rig.GetComponent<NeoControllerInput>()) rig.AddComponent<NeoControllerInput>();
                var right=Hand("Right");
                var left=Hand("Left");
                Check(right.xrController.name=="Right Controller" && left.xrController.name=="Left Controller" &&
                    right.xrController.currentControllerState!=left.xrController.currentControllerState,
                    "right and left XRI have distinct controller states");
                Check(right.allowHoveredActivate && left.allowHoveredActivate &&
                    right.allowActivate && left.allowActivate,"both hand rays allow hovered trigger actions");
                if(R13)
                {
                    Check(left.raycastTriggerInteraction==QueryTriggerInteraction.Ignore &&
                        right.raycastTriggerInteraction==QueryTriggerInteraction.Ignore,
                        "real prefab hand rays still ignore triggers; no global input change");
                    HelmetCueCases(air,suit,left,right);
                    var exit=air.ExitCueControl;
                    Check(exit && !exit.gameObject.activeInHierarchy,"exit plaque does not intercept unrelated controls during pressure");
                    var ladder=GameObject.Find("EVA_Airlock_Ladder").GetComponent<XRBaseInteractable>();
                    var bottom=OrbitAirlock.Rung(3);
                    Check(Aim(left,ladder,bottom,bottom+new Vector3(-.16f,-.54f,.73f)) &&
                        Press(left,right,ladder) && air.CurrentState==EVAAirlockState.PressurizedIndoors &&
                        air.StatusBanner.Contains("泄压"),"visible rung is already hittable, but pressure safety still blocks exit");
                }
                var vent=air.DepressurizeButtonTransform.GetComponent<XRBaseInteractable>();
                var fill=GameObject.Find("EVA_Btn_Repressurize").GetComponent<XRBaseInteractable>();
                var boards=Get<Transform[]>(cockpit,"keys");
                var ventFace=boards[0].Find("EVA_Cue_Depress");
                var fillFace=boards[1].Find("EVA_Cue_Repress");
                var ventCol=vent.GetComponent<Collider>();
                var fillCol=fill.GetComponent<Collider>();
                Say($"vent actual visual={ventFace.position:F3} forward={boards[0].forward:F3} collider={ventCol.bounds} layers={vent.gameObject.layer}/{vent.interactionLayers.value}");
                Say($"fill actual visual={fillFace.position:F3} forward={boards[1].forward:F3} collider={fillCol.bounds}");
                var view=boards[0].forward;
                var point=ventFace.position;
                var from=point+view*.58f+boards[0].right*.16f;
                if(Aim(right,vent,point,from))
                {
                    Check(Press(right,left,vent) && air.StatusBanner.Contains("头盔"),"right-only vent press reports no helmet");
                    Check(air.CurrentState==EVAAirlockState.PressurizedIndoors,"helmet safety gate remains in place");
                    var standing=point+view*1.35f;
                    Check(Aim(right,vent,point,standing) && right.interactionManager.IsSelectPossible(right,vent) &&
                        Press(right,left,vent) && air.StatusBanner.Contains("头盔"),
                        "standing console reach (1.35m) allows vent hover, select, and trigger");
                    var far=point+view*2.05f;
                    if(Aim(right,vent,point,far))
                    {
                        Check(!right.interactionManager.IsSelectPossible(right,vent),
                            "distant vent (2.05m) cannot be selected");
                        Press(right,left,vent);
                        Check(air.StatusBanner.Contains("靠近") && air.CurrentState==EVAAirlockState.PressurizedIndoors,
                            "overreach feedback does not open the valve");
                    }
                    else Check(!right.interactionManager.IsSelectPossible(right,vent),
                        "distant vent cannot be selected");
                }
                else Check(false,"visible vent center routes to the right XRI button");
                foreach(var xy in new[]{new Vector2(0,-.069f),new Vector2(.051f,0),new Vector2(-.051f,.065f)})
                {
                    var visible=ventFace.TransformPoint(xy.x*1000,xy.y*1000,0);
                    Check(Aim(right,vent,visible,from),"right ray can reach visible vent face "+xy);
                }
                var p2=fillFace.position;
                Check(Aim(right,fill,p2,p2+view*.54f), "visible fill center routes separately");
                Check(Aim(right,fill,p2,p2+view*1.35f) && right.interactionManager.IsSelectPossible(right,fill),
                    "R15 standing console reach (1.35m) allows repressurize select");
                var farFill=p2+view*2.05f;
                if(Aim(right,fill,p2,farFill))
                    Check(!right.interactionManager.IsSelectPossible(right,fill),
                        "R15 distant repressurize (2.05m) cannot be selected");
                else Check(!right.interactionManager.IsSelectPossible(right,fill),
                    "R15 distant repressurize cannot be selected");
                Check(Aim(left,vent,point,point+view*.53f-boards[0].right*.15f) && Press(left,right,vent) &&
                    air.StatusBanner.Contains("头盔"),"left trigger independently reaches same vent gate");
                var helmet=Get<XRGrabInteractable>(suit,"helmetPropGrab");
                var hull=helmet.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
                Check(hull.Length>0,"physical helmet has a visible model");
                if(hull.Length==0)throw new Exception("no visible helmet");
                var bounds=hull[0].bounds;
                foreach(var r in hull.Skip(1))bounds.Encapsulate(r.bounds);
                var hitBox=helmet.colliders.First();
                Say($"helmet visible={bounds} collider={hitBox.bounds}; center delta={Vector3.Distance(bounds.center,hitBox.bounds.center)*1000:F1}mm");
                for(var i=0;i<2;i++)
                {
                    var ray=i==0?right:left;
                    var other=i==0?left:right;
                    if(i==1) suit.UnequipAll();
                    var h=bounds.center;
                    var open=(new Vector3(0,h.y,8.20f)-h).normalized;
                    var start=h+open*.50f+Vector3.up*.014f;
                    bool acquired=Aim(ray,helmet,h,start);
                    Check(acquired,ray.xrController.name+" can aim at the visible helmet");
                    Check(acquired && Press(ray,other,helmet) && suit.IsHelmetOn,ray.xrController.name+" alone can trigger helmet");
                    suit.UnequipAll();
                    start=h+open*.37f+Vector3.up*.014f;
                    acquired=Aim(ray,helmet,h,start);
                    Check(acquired && Press(ray,other,helmet) && suit.IsHelmetOn,ray.xrController.name+" alone can click helmet from the close approach");
                }
                if(!suit.IsHelmetOn)suit.EquipHelmet();
                var farHelmet=bounds.center+(new Vector3(0,bounds.center.y,8.20f)-bounds.center).normalized*1.26f;
                suit.UnequipAll();
                if(Aim(right,helmet,bounds.center,farHelmet))
                {
                    Press(right,left,helmet);
                    Check(!suit.IsHelmetOn,"right trigger cannot wear a distant helmet");
                }
                else Check(!right.interactionManager.IsSelectPossible(right,helmet),"distant helmet is not reachable");
                suit.EquipHelmet();
                var indoorJet=Get<XRBaseInteractable>(suit,"jetpackSwitchInteractable");
                var indoorJetCol=indoorJet?indoorJet.GetComponentInChildren<Collider>(true):null;
                Check(!indoorJet || (!indoorJet.enabled && (!indoorJetCol || !indoorJetCol.enabled)),
                    "chest jetpack switch disabled indoors so it cannot block airlock clicks");
                var standingVent=point+view*1.35f;
                if(Aim(right,vent,point,standingVent))
                {
                    right.interactionManager.SelectEnter((IXRSelectInteractor)right,(IXRSelectInteractable)vent);
                    right.interactionManager.SelectExit((IXRSelectInteractor)right,(IXRSelectInteractable)vent);
                    Check(air.CurrentState==EVAAirlockState.PressurizedIndoors &&
                          air.StatusBanner.Contains("开窗"),
                          "standing grip select reaches vent and respects formal EVA gate");
                    Press(right,left,vent);
                    Check(air.CurrentState==EVAAirlockState.PressurizedIndoors &&
                          air.StatusBanner.Contains("开窗"),
                          "the right trigger cannot bypass the formal EVA gate");
                    var mission=StationMissionManager.Instance;
                    var type=typeof(StationMissionManager);
                    var full=type.GetProperty("FullPatrol");
                    full.SetValue(mission,false);
                    Press(right,left,vent);
                    Check(air.CurrentState==EVAAirlockState.PressurizedIndoors &&
                        air.StatusBanner.Contains("短版"),"short scenario remains unable to vent for EVA");
                    full.SetValue(mission,true);
                    type.GetProperty("WindowFullyOpen").SetValue(mission,true);
                    Call(air,"UnlockFormalEVA");
                    Press(right,left,vent);
                    Check(air.CurrentState==EVAAirlockState.Depressurizing,"standing right trigger starts vent after prerequisites");
                }
                else Check(false,"right trigger reaches vent after donning helmet");
                if(R13 && air.CurrentState==EVAAirlockState.Depressurizing)
                {
                    runningFlight=true;
                    air.StartCoroutine(R13Climb(air,rig.transform,left,right));
                    return;
                }
                Say($"pass={pass} fail={fail}");
                Finish(Baseline || fail==0?0:1);
            }
            catch(Exception e){Debug.LogException(e);Finish(1);}
        }
    }
}
