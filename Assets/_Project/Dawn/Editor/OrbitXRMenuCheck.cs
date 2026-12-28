using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace SpaceStationVR.Dawn.EditorTools
{
    // Run in batch mode without -quit. Use the real scene and XRI graphic raycaster.
    // Controller pose and click events are injected, not physical device readings.
    public static class OrbitXRMenuCheck
    {
        const string Key="Orbit.TestXRMenu";
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
        static double deadline;
        static bool started;
        static int readyAt;
        static int[] masks;
        static int releaseStage;
        static double releaseWaitUntil; // Simulation time: slow editor frames must not shorten the physics sample.
        static SpaceStationVR.Interaction.ZeroGProp testProp;
        static XRGrabInteractable testGrab;
        static Rigidbody testBody;
        static XRBaseInteractor testHand;
        static SpaceStationVR.Integration.StationPropContainment testContainment;
        static Vector3 testSpawn, testDropPos, testNearPos;
        static void CheckGrips(OrbitMenu menu,int layer)
        {
            var models=(GameObject[])typeof(OrbitMenu).GetField("models",Private).GetValue(menu);
            for(int i=0;i<2;i++)
            {
                var model=models[i];
                var hand=i==0?"Left Controller":"Right Controller";
                Check(model && model.transform.parent.name==hand && model.transform.localPosition.sqrMagnitude<1e-8f &&
                      Quaternion.Angle(model.transform.localRotation,Quaternion.identity)<.01f,hand+" zero-offset SDK mount");
                var meshes=model.GetComponentsInChildren<MeshRenderer>(true);
                Check(meshes.Length>0 && meshes.All(m=>m.gameObject.layer==layer && m.sharedMaterial &&
                      m.sharedMaterial.shader.name=="StarInspector/NeoGrip" && m.sharedMaterial.mainTexture),
                      hand+" textured stereo mesh layer "+layer);
            }
        }
        public static void Run()
        {
            if(!Application.isBatchMode) return;
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainStation.unity");
            SessionState.SetBool(Key,true);
            Init();
            EditorApplication.isPlaying=true;
        }
        [InitializeOnLoadMethod]
        static void Init()
        {
            if(!SessionState.GetBool(Key,false)) return;
            deadline=EditorApplication.timeSinceStartup+90;
            EditorApplication.update-=Tick;
            EditorApplication.update+=Tick;
        }
        static void Check(bool ok,string label)
        {
            if(!ok) throw new Exception(label);
            Debug.Log("[XRMenu] PASS "+label);
        }
        static void CheckStick(Unity.XR.CoreUtils.XROrigin rig)
        {
            var neo=rig.gameObject.AddComponent<NeoControllerInput>();
            var drive=typeof(NeoControllerInput).GetMethod("Drive",Private);
            void Push(Vector2 input,bool lt=false,bool rt=false,bool click=false)=>
                drive.Invoke(neo,new object[]{input,click,lt,rt,.05f});
            var eye=rig.Camera.transform;
            eye.localPosition=new Vector3(.23f,.19f,-.12f);
            eye.localRotation=Quaternion.Euler(0,42,0);
            var pos=eye.position;
            var head=eye.localRotation;
            for(int i=0;i<12;i++) Push(Vector2.up);
            Check(eye.forward.y>.32f && neo.ElevationInput==0,"up stick looks up without ascent");
            for(int i=0;i<24;i++) Push(Vector2.down);
            Check(eye.forward.y<-.32f && neo.ElevationInput==0,"down stick looks down without descent");
            Check(Vector3.Distance(pos,eye.position)<.001f && Quaternion.Angle(head,eye.localRotation)<.05f,"pitch preserves real head pose and position");
            Push(Vector2.zero,click:true);
            Push(Vector2.zero);
            Check(Mathf.Abs(eye.forward.y)<.001f && Vector3.Distance(pos,eye.position)<.001f,"right stick click recenters pitch");
            Push(Vector2.up,click:true);
            Check(neo.ElevationInput>.99f && Mathf.Abs(eye.forward.y)<.001f,"press and tilt reserved for EVA elevation");
            Push(Vector2.zero);
            var loco=UnityEngine.Object.FindObjectOfType<SpaceStationVR.EVA.EVASpaceLocomotion>();
            if(loco)
            {
                var extField=typeof(SpaceStationVR.EVA.EVASpaceLocomotion).GetField("isExteriorActive",Private);
                extField.SetValue(loco,true);
                loco.SetJetpackEnabled(true);
                Push(Vector2.down);
                Check(neo.ElevationInput<-.99f && Mathf.Abs(eye.forward.y)<.001f,"R17 jetpack right-stick down descends directly without pitching");
                Push(Vector2.up);
                Check(neo.ElevationInput>.99f && Mathf.Abs(eye.forward.y)<.001f,"R17 jetpack right-stick up ascends directly without pitching");
                Push(Vector2.zero);
                loco.SetJetpackEnabled(false);
                extField.SetValue(loco,false);
            }
            var rays=rig.GetComponentsInChildren<XRRayInteractor>(true);
            Check(rays.All(x=>!x.allowAnchorControl),"XRI duplicate anchor input disabled");
            foreach(bool left in new[]{false,true})
            {
                var name=left?"Left Controller":"Right Controller";
                var ctl=rig.GetComponentsInChildren<ActionBasedController>(true).Single(x=>x.name==name);
                ctl.gameObject.SetActive(true);
                XRBaseInteractor hand=left?(XRBaseInteractor)ctl.GetComponentInChildren<XRDirectInteractor>(true):
                    ctl.GetComponentsInChildren<XRRayInteractor>(true).Single(x=>x.name=="Ray Interactor");
                hand.gameObject.SetActive(true);
                var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
                obj.name="TestItem";
                obj.transform.position=hand.transform.position;
                obj.transform.localScale=Vector3.one*.08f;
                obj.AddComponent<Rigidbody>().useGravity=false;
                var grab=obj.AddComponent<XRGrabInteractable>();
                grab.movementType=XRBaseInteractable.MovementType.Instantaneous;
                grab.attachEaseInTime=0;
                grab.throwOnDetach=false;
                void TickGrab()=>grab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                TickGrab();
                var manager=hand.interactionManager;
                manager.SelectEnter((IXRSelectInteractor)hand,(IXRSelectInteractable)grab);
                TickGrab();
                Check(grab.isSelected && hand.hasSelection,name+" XRI test grab");
                var view=eye.rotation;
                var item=obj.transform.rotation;
                var point=obj.transform.position;
                Push(Vector2.right,left,!left);
                TickGrab();
                Check(Quaternion.Angle(item,obj.transform.rotation)>4 && Quaternion.Angle(view,eye.rotation)<.05f,name+" item yaw only");
                Check(Vector3.Dot((obj.transform.rotation*Quaternion.Inverse(item))*(-eye.forward),eye.right)<-.07f,
                      name+" right stick turns object clockwise from above");
                item=obj.transform.rotation;
                Push(Vector2.up,left,!left);
                TickGrab();
                Check(Quaternion.Angle(item,obj.transform.rotation)>4 && Quaternion.Angle(view,eye.rotation)<.05f &&
                    Vector3.Distance(point,obj.transform.position)<.001f && neo.ElevationInput==0,name+" item pitch only without changing reach");
                Check(Vector3.Dot((obj.transform.rotation*Quaternion.Inverse(item))*(-eye.forward),eye.up)>.07f,
                      name+" up stick rolls visible face up");
                item=obj.transform.rotation;
                grab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.OnBeforeRender);
                Check(Quaternion.Angle(item,obj.transform.rotation)<.05f,name+" one increment per sample");
                Push(Vector2.down,left,!left);
                TickGrab();
                Check(Vector3.Dot((obj.transform.rotation*Quaternion.Inverse(item))*(-eye.forward),eye.up)<-.07f,
                      name+" down stick rolls visible face down");
                item=obj.transform.rotation;
                Push(Vector2.left,left,!left);
                TickGrab();
                Check(Vector3.Dot((obj.transform.rotation*Quaternion.Inverse(item))*(-eye.forward),eye.right)>.07f,
                      name+" left stick turns object counter-clockwise from above");
                item=obj.transform.rotation;
                Push(Vector2.right);
                TickGrab();
                Check(Quaternion.Angle(view,eye.rotation)<.05f && Quaternion.Angle(item,obj.transform.rotation)<.05f,name+" trigger release while deflected");
                Push(Vector2.zero);
                var relative=Quaternion.Inverse(eye.rotation)*obj.transform.rotation;
                Push(Vector2.right,!left,left);
                TickGrab();
                Check(Quaternion.Angle(view,eye.rotation)>2 &&
                      Quaternion.Angle(relative,Quaternion.Inverse(eye.rotation)*obj.transform.rotation)<.1f,name+" wrong trigger leaves view control and grip intact");
                manager.SelectExit((IXRSelectInteractor)hand,(IXRSelectInteractable)grab);
                UnityEngine.Object.Destroy(obj);
            }
        }
        // Run the actual XRI raycast and grab transformer. Only the pose of
        // the test controller is injected; no hit, target or attach is mocked.
        static XRRayInteractor AimAtPart(string hand,XRGrabInteractable grab,float side)
        {
            var controller=GameObject.Find("VR_Player_Rig").GetComponentsInChildren<ActionBasedController>(true)
                .Single(x=>x.name==hand);
            controller.gameObject.SetActive(true);
            var ray=controller.GetComponentsInChildren<XRRayInteractor>(true).Single(x=>x.name=="Ray Interactor");
            ray.gameObject.SetActive(true);
            var box=grab.GetComponent<BoxCollider>();
            var start=box.bounds.center+new Vector3(side,0,.56f);
            var direction=Quaternion.LookRotation(Vector3.back);
            ray.transform.SetPositionAndRotation(start,direction);
            ray.rayOriginTransform.SetPositionAndRotation(start,direction);
            Physics.SyncTransforms();
            // The normal manager may already have sampled the previous pose this frame.
            typeof(XRRayInteractor).GetField("m_SamplePointsFrameUpdated",Private).SetValue(ray,-1);
            ray.PreprocessInteractor(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
            bool hitPart=ray.TryGetCurrent3DRaycastHit(out var hit) && hit.collider==box;
            Check(hitPart && !ray.useForceGrab && ray.interactionManager.IsSelectPossible(ray,grab),
                hand+" real ray targets "+grab.name+" (hit="+hit.collider?.name+")");
            ray.interactionManager.SelectEnter((IXRSelectInteractor)ray,(IXRSelectInteractable)grab);
            var point=grab.GetAttachTransform(ray).position;
            Check(grab.isSelected && Vector3.Distance(point,hit.point)<.001f &&
                  Mathf.Abs(hit.point.x-box.bounds.center.x-side)<.003f,
                  hand+" attaches at the aimed surface, not a fixed end");
            return ray;
        }

        static void CheckGripPivot()
        {
            var stations=StationOps.Instance.Stations;
            Check(stations.Count==3 && stations.All(s=>s.prop.GetComponent<XRGrabInteractable>().useDynamicAttach),
                "three tracked repair parts use dynamic grips");
            var ease=testGrab.attachEaseInTime;
            testGrab.attachEaseInTime=0;
            foreach(bool left in new[]{false,true})
            {
                var side=left?-.10f:.10f;
                var ray=AimAtPart(left?"Left Controller":"Right Controller",testGrab,side);
                var anchor=testGrab.GetAttachTransform(ray).position;
                var obj=testGrab.transform;
                var lever=Quaternion.Inverse(obj.rotation)*(anchor-obj.position);
                testGrab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                var original=testGrab.GetTargetPose();
                Check(Vector3.Distance(original.position,obj.position)<.002f && Quaternion.Angle(original.rotation,obj.rotation)<.1f,
                    "grip starts without a jump on "+(left?"left":"right")+" edge");
                NeoItemRotation.Rotate(testGrab,Camera.main.transform,new Vector2(38,21));
                testGrab.ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase.Dynamic);
                var pose=testGrab.GetTargetPose();
                float error=Vector3.Distance(pose.position+pose.rotation*lever,anchor);
                Check(Quaternion.Angle(original.rotation,pose.rotation)>35 && error<.002f,
                    "off-centre yaw and pitch preserve grip, error="+(1000*error).ToString("F2")+"mm");
                var contact=typeof(OrbitMenu).GetMethod("TryHeldContact",BindingFlags.Static|BindingFlags.NonPublic);
                object[] args={ray,Vector3.zero};
                Check((bool)contact.Invoke(null,args) && Vector3.Distance((Vector3)args[1],anchor)<.002f,
                      "flight beam ends at selected grip");
                ray.interactionManager.SelectExit((IXRSelectInteractor)ray,(IXRSelectInteractable)testGrab);
                Check(!(bool)contact.Invoke(null,args),"flight beam releases its grip marker");
            }
            testGrab.attachEaseInTime=ease;
            testProp.ResetProp();
        }

        static void BeginPropReleaseCheck(Unity.XR.CoreUtils.XROrigin rig)
        {
            var go=GameObject.Find("Prop_BatteryCell");
            testProp=go?go.GetComponent<SpaceStationVR.Interaction.ZeroGProp>():null;
            testGrab=go?go.GetComponent<XRGrabInteractable>():null;
            testBody=go?go.GetComponent<Rigidbody>():null;
            testContainment=UnityEngine.Object.FindObjectOfType<SpaceStationVR.Integration.StationPropContainment>();
            Check(testProp && testGrab && testBody && testContainment,"real zero-g battery and containment present");
            var ctl=rig.GetComponentsInChildren<ActionBasedController>(true).Single(x=>x.name=="Right Controller");
            ctl.gameObject.SetActive(true);
            testHand=ctl.GetComponentInChildren<XRDirectInteractor>(true);
            testHand.gameObject.SetActive(true);
            testSpawn=testProp.SpawnPosition;
            testDropPos=new Vector3(.45f,-.25f,1.35f);
            Check(Vector3.Distance(testDropPos,testSpawn)>3.2f,"test release point exceeds legacy 3m recall threshold");
            testProp.PresentForPickup(testDropPos);
            ctl.transform.position=testDropPos;
            releaseStage=1;
            releaseWaitUntil=Time.fixedTimeAsDouble+.08;
        }
        static void StepPropReleaseCheck()
        {
            if(Time.fixedTimeAsDouble<releaseWaitUntil) return;
            var manager=testHand.interactionManager;
            if(releaseStage==1)
            {
                manager.SelectEnter((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                Check(testGrab.isSelected && testProp.IsGrabbed && !testProp.IsDocked && !testBody.isKinematic,
                    "recalled battery grabbed >3m from spawn");
                releaseStage=2;
                releaseWaitUntil=Time.fixedTimeAsDouble+.08;
                return;
            }
            if(releaseStage==2)
            {
                manager.SelectExit((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                testDropPos=testProp.transform.position;
                Check(!testGrab.isSelected && !testProp.IsGrabbed && !testBody.isKinematic,
                    "recalled battery released into free zero-g drift");
                releaseStage=3;
                releaseWaitUntil=Time.fixedTimeAsDouble+.45;
                return;
            }
            if(releaseStage==3)
            {
                Check(!testProp.IsRecalling,"released >3m prop does not trigger auto-recall");
                Check(!testBody.isKinematic,"released >3m prop stays non-kinematic");
                Check(Vector3.Distance(testProp.transform.position,testDropPos)<.25f &&
                      Vector3.Distance(testProp.transform.position,testSpawn)>3.0f,
                    "released >3m prop stays near drop point without flying back");
                testNearPos=testSpawn+new Vector3(-.55f,.22f,.55f);
                Check(Vector3.Distance(testNearPos,testSpawn)<1.0f,"near-spawn test point inside legacy 1.15m pocket");
                testBody.velocity=Vector3.zero;
                testBody.angularVelocity=Vector3.zero;
                testBody.position=testProp.transform.position=testNearPos;
                // Move the test hand instantly, not the real part: no artificial throw velocity.
                testHand.transform.position=testNearPos;
                manager.SelectEnter((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                Check(testProp.IsGrabbed,"near-spawn battery selected by the real XRI hand");
                manager.SelectExit((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                Check(!testGrab.isSelected && !testBody.isKinematic,"near-spawn release enters free drift");
                releaseStage=4;
                releaseWaitUntil=Time.fixedTimeAsDouble+.80;
                return;
            }
            if(releaseStage==4)
            {
                var drift=Vector3.Distance(testBody.position,testNearPos);
                Debug.Log($"[XRMenu] near-spawn drift={drift*1000f:F2}mm speed={testBody.velocity.magnitude:F4}m/s");
                Check(!testProp.IsRecalling && !testBody.isKinematic && !testProp.IsInserted && drift<.01f,
                    "released near-spawn prop is not pulled back to spawn");
                testContainment.enabled=false;
                var lost=testSpawn+new Vector3(0f,0f,22f);
                testBody.velocity=Vector3.zero;
                testBody.angularVelocity=Vector3.zero;
                testBody.position=testProp.transform.position=lost;
                releaseStage=5;
                releaseWaitUntil=Time.fixedTimeAsDouble+.12;
                return;
            }
            if(releaseStage==5)
            {
                Check(testProp.IsRecalling,"out-of-station >20m failsafe recall still triggers");
                // Intercept the returning battery and let go before another FixedUpdate.
                testBody.position=testProp.transform.position=testDropPos;
                testHand.transform.position=testDropPos;
                manager.SelectEnter((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                Check(testProp.IsGrabbed && !testProp.IsRecalling,"grab cancels recall synchronously");
                manager.SelectExit((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                Check(!testProp.IsGrabbed && !testProp.IsRecalling && !testBody.isKinematic,
                    "same-frame grab and release do not resume recall");
                testContainment.enabled=true;
                testProp.ResetProp();
                releaseStage=6;
                releaseWaitUntil=Time.fixedTimeAsDouble+.12;
                return;
            }
            if(releaseStage==6)
            {
                Check(Vector3.Distance(testProp.SpawnPosition,testSpawn)<.001f &&
                      !testProp.IsRecalling && testProp.IsDocked && testBody.isKinematic &&
                      Vector3.Distance(testProp.transform.position,testSpawn)<.05f,
                    "ResetProp preserves SpawnPosition and resets cleanly");
                testProp.PresentForPickup(testDropPos);
                testBody.rotation=testProp.transform.rotation=Quaternion.identity;
                releaseStage=7;
                releaseWaitUntil=Time.fixedTimeAsDouble+.12;
                return;
            }
            if(releaseStage==7)
            {
                CheckGripPivot();
                var st=StationOps.Instance.Find("BioLab");
                var mount=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
                var box=st.prop.GetComponent<Collider>();
                var hood=GameObject.Find("Cupola_GrowHood").GetComponent<Collider>();
                var button=st.extra.pivot.GetComponent<Collider>();
                Check(Physics.GetIgnoreCollision(box,hood) && Physics.GetIgnoreCollision(box,button) &&
                      button.enabled && hood.enabled && !Physics.GetIgnoreCollision(testGrab.GetComponent<Collider>(),hood),
                      "only the planter clears the hood and probe, other collisions remain");
                var filter=StationOps.Instance.Find("LifeSupport").prop.GetComponent<XRGrabInteractable>();
                Check(!manager.IsSelectPossible(st.socket,filter),"BioLab still rejects the air filter");
                testProp=st.zeroG;
                testGrab=st.prop.GetComponent<XRGrabInteractable>();
                testBody=st.prop.GetComponent<Rigidbody>();
                testProp.PresentForPickup(mount.position+Vector3.forward*.29f);
                testBody.rotation=st.prop.rotation=mount.rotation;
                releaseStage=8;
                releaseWaitUntil=Time.fixedTimeAsDouble+.28;
                return;
            }
            if(releaseStage==8)
            {
                var st=StationOps.Instance.Find("BioLab");
                var mount=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
                Check(testProp.IsDocked && !testProp.IsInserted && !st.standby,"recalled planter cannot auto-install");
                testHand.transform.position=st.prop.position;
                manager.SelectEnter((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                testBody.position=st.prop.position=mount.position+Vector3.forward*.70f;
                testBody.rotation=st.prop.rotation=mount.rotation*Quaternion.Euler(0,180,0);
                Check(testProp.IsGrabbed && !st.socket.hasSelection,"plant held without premature capture");
                manager.SelectExit((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                releaseStage=9;
                releaseWaitUntil=Time.fixedTimeAsDouble+.22;
                return;
            }
            if(releaseStage==9)
            {
                var st=StationOps.Instance.Find("BioLab");
                var mount=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
                Check(!testProp.IsInserted && !st.standby && !st.socketSuppressed &&
                    Vector3.Distance(st.prop.position,mount.position)>.50f,"distant reversed plant stays free and does not lock socket");
                st.socket.enabled=false;
                testHand.transform.position=st.prop.position;
                manager.SelectEnter((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                testBody.position=st.prop.position=mount.position+Vector3.forward*.29f;
                manager.SelectExit((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                Check(!st.socket.enabled && !testProp.IsInserted && !st.standby,"disabled socket not bypassed on release");
                testProp.ResetProp();
                st.socket.enabled=true;
                testProp.PresentForPickup(testDropPos);
                testBody.rotation=testProp.transform.rotation=Quaternion.identity;
                releaseStage=10;
                releaseWaitUntil=Time.fixedTimeAsDouble+.15;
                return;
            }
            if(releaseStage==10)
            {
                var st=StationOps.Instance.Find("BioLab");
                var mount=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
                var ray=AimAtPart("Right Controller",testGrab,.08f);
                // Reproduce the blocked approach: release just in front of the probe, reversed.
                testBody.position=st.prop.position=mount.position+Vector3.forward*.29f;
                testBody.rotation=st.prop.rotation=mount.rotation*Quaternion.Euler(0,180,0);
                Physics.SyncTransforms();
                Check(testProp.IsGrabbed && !testProp.IsInserted && !st.standby,"reversed planter stays in hand until grip release");
                manager.SelectExit((IXRSelectInteractor)ray,(IXRSelectInteractable)testGrab);
                Check(testProp.IsInserted && st.socket.hasSelection && st.repair.IsModuleInserted && st.standby,
                    "reversed 29cm release enters real BioLab socket and standby");
                releaseStage=11;
                releaseWaitUntil=Time.fixedTimeAsDouble+.65;
                return;
            }
            if(releaseStage==11)
            {
                var st=StationOps.Instance.Find("BioLab");
                var mount=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
                Check(testProp.IsInserted && !testProp.IsGrabbed && st.standby && !st.completed &&
                      !st.repair.HasRepairedThisRound && !st.socketSuppressed &&
                      Vector3.Distance(st.prop.position,mount.position)<.003f && Quaternion.Angle(st.prop.rotation,mount.rotation)<.2f,
                      "BioLab stable after physics with canonical mount and no skipped repair");
                testProp.ResetProp();
                releaseStage=12;
                releaseWaitUntil=Time.fixedTimeAsDouble+.16;
                return;
            }
            if(releaseStage==12)
            {
                var st=StationOps.Instance.Find("BioLab");
                Check(testProp.IsDocked && !testProp.IsInserted && !st.socket.hasSelection && !st.standby &&
                      Vector3.Distance(st.prop.position,testProp.SpawnPosition)<.003f,"BioLab reset clears socket without recapture");
                // A reset/cancel is not a deliberate hand release, even over the socket.
                var mount=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
                testHand.transform.position=st.prop.position;
                manager.SelectEnter((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                testBody.position=st.prop.position=mount.position+Vector3.forward*.30f;
                Check(testProp.IsGrabbed,"direct hand picks the plant up again after reset");
                testProp.ResetProp();
                Check(!st.socket.hasSelection && !st.standby && testProp.IsDocked,"cancelled grip never auto-docks");
                releaseStage=13;
                releaseWaitUntil=Time.fixedTimeAsDouble+.16;
                return;
            }
            if(releaseStage==13)
            {
                var st=StationOps.Instance.Find("BioLab");
                var mount=st.socket.attachTransform?st.socket.attachTransform:st.socket.transform;
                testHand.transform.position=st.prop.position;
                manager.SelectEnter((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                testBody.position=st.prop.position=mount.position+new Vector3(.09f,.05f,.37f);
                testBody.rotation=st.prop.rotation=mount.rotation*Quaternion.Euler(120,45,-70);
                manager.SelectExit((IXRSelectInteractor)testHand,(IXRSelectInteractable)testGrab);
                releaseStage=14;
                releaseWaitUntil=Time.fixedTimeAsDouble+.43;
                return;
            }
            if(releaseStage==14)
            {
                var st=StationOps.Instance.Find("BioLab");
                Check(st.socket.hasSelection && st.repair.IsModuleInserted && st.standby &&
                    !st.completed && testProp.IsInserted,"BioLab direct grip docks after reset and preserves next step");
                CheckR15FullRouteFixes();
                releaseStage=0;
                Finish(0);
            }
        }

        static void CheckR15FullRouteFixes()
        {
            var rigObj=GameObject.Find("VR_Player_Rig");
            var rig=rigObj.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            var rightCtl=rigObj.GetComponentsInChildren<ActionBasedController>(true).Single(x=>x.name=="Right Controller");
            rightCtl.gameObject.SetActive(true);
            var ray=rightCtl.GetComponentsInChildren<XRRayInteractor>(true).Single(x=>x.name=="Ray Interactor");
            ray.gameObject.SetActive(true);
            var mission=StarPatrol.UI.StationMissionManager.Instance;
            var st=StationOps.Instance.Find("BioLab");
            var shift=mission.Shift;
            // Bring BioLab into calibrated manual-repair mode (shift.Ready(2) == true).
            for(int k=0;k<20 && !shift.Ready(2);k++) shift.Key(2,shift.Water<shift.Low?2:0);
            Check(shift.Ready(2),"BioLab calibrated for R15 manual-repair check");
            st.console.Invoke("LateUpdate",0f);
            typeof(OrbitConsole).GetMethod("Refresh",Private).Invoke(st.console,new object[]{false});
            Check(st.console.Service && st.console.Service.gameObject.activeSelf,"BioLab OrbitService active when calibrated");

            // 1. Console bottom keys must not corrupt calibration while in manual repair mode.
            var key1=st.console.Key(1).GetComponent<XRSimpleInteractable>();
            var key0=st.console.Key(0).GetComponent<XRSimpleInteractable>();
            typeof(OrbitConsole).GetField("nextInput",Private).SetValue(st.console,0f);
            key1.activated.Invoke(new ActivateEventArgs());
            Check(shift.Ready(2) && !shift.Pumping && st.console.Service.Locked,
                "R15 console middle key locks anti-rebound without starting pump");
            typeof(OrbitConsole).GetField("nextInput",Private).SetValue(st.console,0f);
            key0.activated.Invoke(new ActivateEventArgs());
            Check(st.console.LessonOpen && shift.Ready(2),
                "R15 console left key opens lesson without draining water");
            typeof(OrbitConsole).GetField("nextInput",Private).SetValue(st.console,0f);
            key1.activated.Invoke(new ActivateEventArgs());
            Check(!st.console.LessonOpen,"R15 console middle key closes lesson");

            // 2. OrbitService lever accepts VR trigger drag within 1.55m and rejects 2.05m.
            var gripTf=st.console.Service.Handle;
            var gripInput=gripTf.GetComponent<XRSimpleInteractable>();
            var gripGate=gripInput.GetComponent<SpaceStationVR.Interaction.ReachGate>();
            Check(gripGate && gripGate.MaxRayDistance>=1.54f,"R15 OrbitService lever ReachGate widened to 1.55m");
            ray.transform.position=gripTf.position-gripTf.forward*1.20f;
            ray.transform.rotation=Quaternion.LookRotation(gripTf.position-ray.transform.position);
            ray.rayOriginTransform.SetPositionAndRotation(ray.transform.position,ray.transform.rotation);
            Physics.SyncTransforms();
            gripInput.activated.Invoke(new ActivateEventArgs{interactorObject=ray,interactableObject=gripInput});
            bool dragging=(bool)typeof(OrbitService).GetField("dragging",Private).GetValue(st.console.Service);
            Check(dragging,"R15 OrbitService lever responds to VR trigger at 1.20m");
            gripInput.deactivated.Invoke(new DeactivateEventArgs{interactorObject=ray,interactableObject=gripInput});
            dragging=(bool)typeof(OrbitService).GetField("dragging",Private).GetValue(st.console.Service);
            Check(!dragging,"R15 OrbitService VR trigger drag ends on deactivate");

            // 3. Red restart button responds to Grip (selectEntered) at 1.20m and rejects 2.05m.
            var restartGate=st.restart.GetComponent<SpaceStationVR.Interaction.ReachGate>();
            Check(restartGate && restartGate.MaxRayDistance>=1.54f,"R15 red restart ReachGate widened to 1.55m");
            var rCol=st.restart.GetComponentInChildren<Collider>();
            ray.transform.position=rCol.bounds.center+Vector3.forward*2.05f;
            Check(!restartGate.Process(ray,st.restart),"R15 red restart rejects distant 2.05m grip");
            ray.transform.position=rCol.bounds.center+Vector3.forward*1.15f;
            Check(restartGate.Process(ray,st.restart),"R15 red restart allows standing 1.15m grip");
            st.restart.selectEntered.Invoke(new SelectEnterEventArgs{interactorObject=ray,interactableObject=st.restart});
            Check(st.extra.animating || st.extra.done,"R15 red restart responds to VR grip selectEntered");

            // 4. Report Study modal refreshes menuButtons and blocks punch-through to Btn_Menu.
            var holo=UnityEngine.Object.FindObjectOfType<StarPatrol.UI.HoloUIManager>();
            var menu=OrbitMenu.Current;
            var menuType=typeof(OrbitMenu);
            var launchPos=(Vector3)menuType.GetField("launch",Private).GetValue(menu);
            mission.CompletePowerRepair();
            mission.CompleteLifeRepair();
            mission.CompleteBioRepair();
            mission.FinishReturn(12f);
            var showMethod=menuType.GetMethod("Show",Private);
            var reportEnum=Enum.Parse(menuType.GetNestedType("Page",Private),"Report");
            showMethod.Invoke(menu,new object[]{reportEnum});
            var study=holo.resultPanel.transform.Find("Study").GetComponent<OrbitReview>();
            var btns=(List<Button>)menuType.GetField("menuButtons",Private).GetValue(menu);
            Check(btns.Any(b=>b.name=="Btn_Menu") && btns.Any(b=>b.name=="Btn_Assay"),"R15 report page lists footer buttons");
            study.Open();
            Check(study.gameObject.activeInHierarchy && btns.Count>0 &&
                btns.All(b=>b.transform.IsChildOf(study.transform)) &&
                !btns.Any(b=>b.name=="Btn_Menu" || b.name=="Btn_Assay"),
                "R15 report Study modal restricts menuButtons and blocks punch-through");
            study.Close();
            Check(btns.Any(b=>b.name=="Btn_Menu"),"R15 closing Study restores report menuButtons");

            // 5. Clicking Btn_Assay ("再巡一班") resets player rig position and NeoControllerInput pitch.
            rig.transform.position=new Vector3(0f,0f,8.6f);
            var neo=rigObj.GetComponent<NeoControllerInput>();
            var drive=typeof(NeoControllerInput).GetMethod("Drive",Private);
            for(int i=0;i<10;i++) drive.Invoke(neo,new object[]{Vector2.up,false,false,false,.05f});
            Check(rig.Camera.transform.forward.y>.20f,"R15 test pitch tilted before replay");
            holo.OnClickAssay();
            Check(Vector3.Distance(rig.transform.position,launchPos)<.05f &&
                Mathf.Abs(rig.Camera.transform.forward.y)<.05f,
                "R15 Btn_Assay replay resets player rig to spawn and clears pitch");
        }
        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline) throw new TimeoutException("menu test");
                if(!EditorApplication.isPlaying || Time.frameCount<20) return;
                if(releaseStage>0) { StepPropReleaseCheck(); return; }
                var menu=OrbitMenu.Current;
                if(!menu) return;
                if(started)
                {
                    if(menu.ActivePage!="Flight" || OrbitMenu.Blocked) return;
                    Check(!OrbitMenu.Blocked,"flight unlocked");
                    CheckGrips(menu,0);
                    var rig=GameObject.Find("VR_Player_Rig").GetComponent<Unity.XR.CoreUtils.XROrigin>();
                    var camera=rig.Camera.transform;
                    var pos=camera.position;
                    var local=camera.localRotation;
                    var before=rig.transform.eulerAngles.y;
                    float step=NeoControllerInput.TurnDegrees(Vector2.right,1f/72);
                    Check(step>0 && step<1 && NeoControllerInput.TurnDegrees(Vector2.left,1f/72)==-step,"signed continuous yaw");
                    Check(NeoControllerInput.TurnDegrees(Vector2.up,1f/72)==0 &&
                          NeoControllerInput.TurnDegrees(new Vector2(.15f,0),1f/72)==0,"vertical stick and drift do not turn");
                    for(int frame=0;frame<72;frame++) rig.RotateAroundCameraUsingOriginUp(step);
                    Check(Mathf.Abs(Mathf.DeltaAngle(before,rig.transform.eulerAngles.y)-60)<.01f,"60 degrees per second");
                    Check(Vector3.Distance(pos,camera.position)<.001f && Quaternion.Angle(local,camera.localRotation)<.01f,"eye pivot and head pose preserved");
                    if(Array.IndexOf(Environment.GetCommandLineArgs(),"-orbitLite")>=0)
                    {
                        var rows=new List<string>();
                        foreach(var r in UnityEngine.Object.FindObjectsOfType<MeshRenderer>())
                        {
                            var mf=r.GetComponent<MeshFilter>();
                            if(!r.enabled || !mf || !mf.sharedMesh) continue;
                            var mesh=mf.sharedMesh;
                            long n=0;
                            // Static batching shares one mesh between many renderers.
                            int first=r.isPartOfStaticBatch?r.subMeshStartIndex:0;
                            int limit=r.isPartOfStaticBatch?Math.Min(mesh.subMeshCount,first+r.sharedMaterials.Length):mesh.subMeshCount;
                            for(int i=first;i<limit;i++) n+=mesh.GetIndexCount(i)/3;
                            var path=r.name;
                            for(var t=r.transform.parent;t;t=t.parent) path=t.name+"/"+path;
                            rows.Add($"{n}\t{r.bounds.center:F1}\t{r.bounds.size:F1}\t{r.sharedMaterial?.shader.name}\t{path}");
                        }
                        System.IO.File.WriteAllLines("Logs/Neo3_meshes.tsv",rows);
                    }
                    CheckStick(rig);
                    BeginPropReleaseCheck(rig);
                    return;
                }
                if(!menu.HomeVisible) return;
                var type=typeof(OrbitMenu);
                void Invoke(string method)=>type.GetMethod(method,Private).Invoke(menu,null);
                var rays=GameObject.Find("VR_Player_Rig").GetComponentsInChildren<XRRayInteractor>(true)
                    .Where(x=>x.name=="Ray Interactor").ToArray();
                if(readyAt==0)
                {
                    Invoke("RestoreWorld");
                    Check(rays.Length==2,"two rig rays");
                    masks=rays.Select(x=>x.raycastMask.value).ToArray();
                    type.GetField("vr",Private).SetValue(menu,true);
                    foreach(var ray in rays)
                    {
                        var ctrl=ray.GetComponentInParent<ActionBasedController>(true);
                        type.GetMethod("InstallGrip",Private).Invoke(menu,new object[]{ctrl.name=="Left Controller"?0:1,ctrl.transform});
                    }
                    menu.ShowHome();
                    CheckGrips(menu,29);
                    readyAt=Time.frameCount+6;
                    return;
                }
                if(Time.frameCount<readyAt) return;
                var root=(RectTransform)type.GetField("root",Private).GetValue(menu);
                var caster=root.GetComponent<TrackedDeviceGraphicRaycaster>();
                var eye=Camera.main.transform;
                var es=UnityEngine.Object.FindObjectOfType<EventSystem>();
                Check(es.GetComponent<XRUIInputModule>().enableXRInput,"XRUI enabled");
                Check(caster.isActiveAndEnabled && root.gameObject.layer==29,"menu raycaster and stage");
                Button Probe(int side,string id)
                {
                    Canvas.ForceUpdateCanvases();
                    var b=root.GetComponentsInChildren<Button>().Single(x=>x.name==id);
                    var from=eye.position+eye.right*(side==0?-.22f:.22f)-eye.up*.24f;
                    var point=b.transform.position;
                    var ev=new TrackedDeviceEventData(es){layerMask=0,rayPoints=new List<Vector3>{from,from+(point-from)*1.3f}};
                    var results=new List<RaycastResult>();
                    caster.Raycast(ev,results);
                    Check(results.Count==0,id+" old zero mask misses");
                    ev.layerMask=rays[side].raycastMask;
                    caster.Raycast(ev,results);
                    Debug.Log($"[XRMenu] {id} mask={ev.layerMask.value} layer={b.gameObject.layer} depth={b.image.depth} canvas={b.image.canvas.name} cull={b.image.canvasRenderer.cull} hits={string.Join(",",results.Select(x=>x.gameObject.name))}");
                    Check(results.Count>0 && results[0].gameObject.GetComponentInParent<Button>()==b,id+" ray "+side+" hits");
                    var target=type.GetMethod("Target",Private).Invoke(menu,new object[]{new Ray(eye.position,point-eye.position),null});
                    Check(ReferenceEquals(target,b),id+" gaze hits");
                    return b;
                }
                var guide=Probe(0,"Guide");
                ExecuteEvents.Execute(guide.gameObject,new PointerEventData(es),ExecuteEvents.pointerClickHandler);
                Check(menu.ActivePage=="Controls","open guide");
                Invoke("Back");
                Check(menu.HomeVisible,"back to home");
                type.GetField("openingEnabled",Private).SetValue(menu,false);
                var launch=Probe(1,"Btn_Start");
                ExecuteEvents.Execute(launch.gameObject,new BaseEventData(es),ExecuteEvents.submitHandler);
                Check(rays.Select(x=>x.raycastMask.value).SequenceEqual(masks),"flight masks restored");
                started=true;
            }
            catch(Exception e){ Debug.LogException(e); Finish(1); }
        }
        static void Finish(int code)
        {
            releaseStage=0;
            SessionState.SetBool(Key,false);
            EditorApplication.update-=Tick;
            EditorApplication.Exit(code);
        }
    }
}
