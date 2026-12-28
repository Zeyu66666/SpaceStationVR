using System;
using System.Collections;
using System.Collections.Generic;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.UI;
using static SpaceStationVR.Dawn.OrbitView;
using Hand=UnityEngine.XR.CommonUsages;

namespace SpaceStationVR.Dawn
{
    // A world canvas on its own render layer. Keep one camera, projection and XR pointer.
    // Only during a modal screen is the scene removed from that camera's culling mask.
    [DefaultExecutionOrder(-710)]
    public sealed partial class OrbitMenu : MonoBehaviour
    {
        const int StageLayer=29;
        const int StageMask=1<<StageLayer;
        enum Page { Flight, Home, Wake, Pause, Report, Controls, Settings, Leave, Quit }
        Page page, origin;
        public static OrbitMenu Current {get;private set;}
        public static bool Blocked => Current && (Current.page!=Page.Flight || Time.frameCount<=Current.suppressUntil);
        public bool Paused => stopped;
        public bool HomeVisible => page==Page.Home;
        public bool InOpening => page==Page.Wake;
        public static float Sensitivity => Current?Current.lookSpeed*.2f:1;
        public static bool ReducedMotion => Current && Current.still;
        public string ActivePage => page.ToString();
        HoloUIManager ui;
        OrbitTerminal console;
        OrbitRecorder recorder;
        EVAStage4Controller stage4;
        EVADesktopPreviewController desk;
        EVAAirlockSequence air;
        DawnSequence dawn;
        StationMicroGravityPlayer motor;
        Transform rig;
        Vector3 launch;
        Quaternion heading;
        StationMissionManager mission;
        Camera eye;
        Canvas shell;
        RectTransform root, home, pause, settings, controls, confirm, backdrop, paper;
        CanvasGroup gate;
        Material panorama;
        int oldMask, suppressUntil=-1;
        CameraClearFlags oldClear;
        Color oldSky;
        bool isolated,stopped,oldPause,restoreMouse,vr,stickWasDown;
        float oldRate;
        Transform deskParent;
        int deskIndex;
        float previousAspect;
        Vector3 fixedCenter;
        Quaternion fixedHeading;
        readonly List<Action> restoreInput=new List<Action>();
        float entered;

        public void Install(HoloUIManager holo,OrbitTerminal board,CanvasGroup curtain)
        {
            ui=holo; console=board; gate=curtain;
            eye=Camera.main;
            rig=GameObject.Find("VR_Player_Rig").transform;
            launch=rig.position; heading=rig.rotation;
            mission=ui.mission;
            dawn=FindObjectOfType<DawnSequence>();
            desk=FindObjectOfType<EVADesktopPreviewController>();
            air=FindObjectOfType<EVAAirlockSequence>();
            motor=FindObjectOfType<StationMicroGravityPlayer>();
            vr=Application.platform==RuntimePlatform.Android || XRSettings.isDeviceActive || eye.stereoEnabled;
            Current=this;
            // The F-04 log stays bolted into the flight console, including on return to the menu.
            ui.transform.SetPositionAndRotation(new Vector3(-1.576f,-.026f,.35f),Quaternion.LookRotation(Vector3.left));
            ui.transform.localScale=Vector3.one*.00150f;
            shell=DawnFonts.WorldCanvas(transform,eye.transform.position,eye.transform.rotation,1920,1080);
            shell.name="Orbit / flight menu";
            shell.worldCamera=eye;
            shell.sortingOrder=96;
            shell.gameObject.AddComponent<GraphicRaycaster>().ignoreReversedGraphics=false;
            var xr=shell.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
            xr.checkFor2DOcclusion=xr.checkFor3DOcclusion=false;
            root=(RectTransform)shell.transform;
            backdrop=Rect(root,"Sky",0,0,1920,1080);
            home=(RectTransform)ui.welcomePanel.transform;
            home.SetParent(root,false);
            Center(home,1920,1080);
            foreach(Transform child in home) child.gameObject.SetActive(false);
            if(home.TryGetComponent<Image>(out var image)) image.enabled=false;
            paper=(RectTransform)ui.resultPanel.transform;
            deskParent=paper.parent; deskIndex=paper.GetSiblingIndex();
            LoadPreferences();
            BuildPages();
            SetLayer(root,StageLayer);
            gate.alpha=1; gate.interactable=gate.blocksRaycasts=true;
            if(mission.IsMissionRunning) EnterFlight(); else ShowHome();
#if UNITY_ANDROID && !UNITY_EDITOR
            // Explicit ADB profiling launch only. Normal headset launches stay at Home.
            using(var player=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using(var activity=player.GetStatic<AndroidJavaObject>("currentActivity"))
            using(var intent=activity.Call<AndroidJavaObject>("getIntent"))
                if(intent.Call<bool>("getBooleanExtra","orbitCabinProbe",false))
                    StartCoroutine(CabinProbe());
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        IEnumerator CabinProbe()
        {
            yield return new WaitForSecondsRealtime(8);
            if(page!=Page.Home || mission.IsMissionRunning) yield break;
            Debug.Log("[NeoPerf] cabin probe");
            bool opening=openingEnabled;
            openingEnabled=false;
            Begin(true);
            openingEnabled=opening;
        }
#endif

        static void Center(RectTransform t,float w,float h)
        {
            t.anchorMin=t.anchorMax=t.pivot=Vector2.one*.5f;
            t.anchoredPosition3D=Vector3.zero;
            t.localRotation=Quaternion.identity;
            t.localScale=Vector3.one;
            t.sizeDelta=new Vector2(w,h);
        }
        static void SetLayer(Transform t,int layer)
        {
            t.gameObject.layer=layer;
            foreach(Transform child in t) SetLayer(child,layer);
        }
        void EnterIsolation()
        {
            if(isolated) return;
            isolated=true;
            if(!vr && EventSystem.current)
            {
                previousNavigation=EventSystem.current.sendNavigationEvents;
                EventSystem.current.sendNavigationEvents=false;
            }
            oldMask=eye.cullingMask; oldClear=eye.clearFlags; oldSky=eye.backgroundColor;
            eye.cullingMask=StageMask;
            eye.clearFlags=CameraClearFlags.SolidColor;
            eye.backgroundColor=Hex(0x020712);
            if(desk && desk.IsDesktopPreviewActive)
            {
                restoreMouse=stopped && desk.IsCursorLocked;
                desk.SetMenuMode(true);
            }
            if(motor && !stopped) motor.Brake();
            foreach(var rc in FindObjectsOfType<BaseRaycaster>())
            {
                if(!rc.isActiveAndEnabled || rc.transform==root) continue;
                if(!(rc is GraphicRaycaster || rc is TrackedDeviceGraphicRaycaster || rc is PhysicsRaycaster)) continue;
                rc.enabled=false;
                restoreInput.Add(()=>{ if(rc) rc.enabled=true; });
            }
            // Modality manager may activate a controller only after the first pose.
            foreach(var interact in FindObjectsOfType<XRBaseInteractor>(true))
            {
                if(interact is EVADesktopHoldInteractor) continue;
                if(interact is XRRayInteractor ray)
                {
                    int mask=ray.raycastMask;
                    bool use=ray.enableUIInteraction;
                    // XRI 2.6 also copies this physics mask to the tracked UI model.
                    // Keep teleport/gaze rays out of the menu.
                    ray.raycastMask=use && !(ray is XRGazeInteractor) ? StageMask : 0;
                    restoreInput.Add(()=>{ if(ray){ ray.raycastMask=mask; ray.enableUIInteraction=use; } });
                    foreach(var line in ray.GetComponentsInChildren<LineRenderer>(true))
                    {
                        int layer=line.gameObject.layer;
                        if(!vr) line.gameObject.layer=StageLayer;
                        restoreInput.Add(()=>{if(line) line.gameObject.layer=layer;});
                    }
                }
                if(interact.hasSelection) continue; // preserve a held part across pause
                var layers=interact.interactionLayers;
                interact.interactionLayers=0;
                restoreInput.Add(()=>{if(interact) interact.interactionLayers=layers;});
            }
            foreach(var move in rig.GetComponentsInChildren<LocomotionProvider>(true))
            {
                if(!move.enabled) continue;
                move.enabled=false;
                restoreInput.Add(()=>{ if(move) move.enabled=true; });
            }
            if(ambience && !ambience.isPlaying) ambience.Play();
            if(vr) StartPointers();
            shell.gameObject.SetActive(true);
            Anchor();
        }
        void RestoreWorld()
        {
            if(!isolated) return;
            isolated=false;
            StopPointers();
            if(!vr && EventSystem.current) EventSystem.current.sendNavigationEvents=previousNavigation;
            if(eye)
            {
                eye.cullingMask=oldMask;
                eye.clearFlags=oldClear;
                eye.backgroundColor=oldSky;
            }
            foreach(var reset in restoreInput) reset();
            restoreInput.Clear();
            if(ambience) ambience.Stop();
            if(shell) shell.gameObject.SetActive(false);
            if(desk && desk.IsDesktopPreviewActive) desk.SetMenuMode(false,restoreMouse);
            restoreMouse=false;
            if(EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            suppressUntil=Time.frameCount+1;
        }
        void Anchor()
        {
            fixedHeading=eye.transform.rotation;
            if(vr)
            {
                Vector3 flat=Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up);
                if(flat.sqrMagnitude<.01f) flat=rig.forward;
                fixedHeading=Quaternion.LookRotation(flat,Vector3.up)*Quaternion.Euler(5,0,0);
            }
            fixedCenter=eye.transform.position+fixedHeading*Vector3.forward*(vr?1.62f:1.45f);
            Resize();
        }
        void Resize()
        {
            var cam=eye.transform;
            if(!vr)
            {
                fixedHeading=cam.rotation;
                fixedCenter=cam.position+cam.forward*1.45f;
            }
            root.SetPositionAndRotation(fixedCenter,fixedHeading);
            float aspect=vr?16f/9:Mathf.Max(.1f,eye.aspect);
            previousAspect=eye.aspect;
            float height=vr?1.08f:2*1.45f*Mathf.Tan(eye.fieldOfView*Mathf.Deg2Rad*.5f);
            float fit=Mathf.Min(1f,aspect/1.38f);
            root.localScale=Vector3.one*(height/1080*fit);
            float width=1080*aspect/fit;
            float h=1080/fit;
            root.sizeDelta=new Vector2(width,h);
            backdrop.sizeDelta=new Vector2(width+6,h+6);
            if(panorama) panorama.SetFloat("_Aspect",width/h);
            LayoutArt(Mathf.Min(2180,width),h);
            paper.localScale=Vector3.one*(vr?1.24f:1.17f);
            paper.anchoredPosition3D=new Vector3(0,-9,0);
        }

        public void ResetRigForNewShift()
        {
            if(desk) desk.ReleaseHeldProp(true);
            if(motor) motor.Brake();
            if(rig && (!dawn || !dawn.Opening))
            {
#if UNITY_ANDROID || UNITY_EDITOR
                if(rig.TryGetComponent<NeoControllerInput>(out var neo)) neo.ResetPitch();
#endif
                rig.SetPositionAndRotation(launch,heading);
                if(desk) desk.ResetViewForShift();
            }
        }

        public void RefreshMenuButtons()
        {
            if(!root) return;
            if(page==Page.Report && paper)
            {
                var study=paper.GetComponentInChildren<OrbitReview>(false);
                if(study && study.gameObject.activeInHierarchy)
                {
                    study.GetComponentsInChildren<Button>(false,menuButtons);
                    return;
                }
            }
            root.GetComponentsInChildren<Button>(false,menuButtons);
        }

        public void ShowHome()
        {
            ResumeTime();
            restoreMouse=false;
            ResetRigForNewShift();
            ui.hudPanel.SetActive(false);
            ui.resultPanel.SetActive(false);
            origin=Page.Home;
            Show(Page.Home);
            Anchor();
        }

        void Show(Page next)
        {
            EnterIsolation();
            focusRow=-1;
            page=next; entered=Time.unscaledTime;
            if(vr) Debug.Log("[OrbitXR] page="+page);
            if(EventSystem.current && !EventSystem.current.alreadySelecting) EventSystem.current.SetSelectedGameObject(null);
            bool report=page==Page.Report;
            if(report && paper.parent!=root)
            {
                paper.SetParent(root,false);
                SetLayer(paper,StageLayer);
                Resize();
            }
            if(!report && paper.parent==root)
            {
                paper.SetParent(deskParent,false);
                paper.SetSiblingIndex(deskIndex);
                SetLayer(paper,deskParent.gameObject.layer);
                Center(paper,1090,650);
            }
            home.gameObject.SetActive(page==Page.Home);
            pause.gameObject.SetActive(page==Page.Pause);
            settings.gameObject.SetActive(page==Page.Settings);
            controls.gameObject.SetActive(page==Page.Controls);
            confirm.gameObject.SetActive(page==Page.Quit || page==Page.Leave);
            ui.resultPanel.SetActive(report);
            RefreshPage();
            Canvas.ForceUpdateCanvases();
            RefreshMenuButtons();
        }
        void Begin(bool full)
        {
            if(page!=Page.Home || mission.IsMissionRunning) return;
            home.gameObject.SetActive(false);
            RestoreWorld();
            page=Page.Wake;
            if(dawn && dawn.WaitingForStart && openingEnabled)
            {
                dawn.PlayOpening();
                StartCoroutine(AfterWake(full));
            }
            else
            {
                if(dawn && dawn.WaitingForStart) dawn.SkipOpening();
                StartShift(full);
            }
        }
        IEnumerator AfterWake(bool full)
        {
            yield return null;
            while(dawn && dawn.Opening) yield return null;
            if(page==Page.Wake) StartShift(full);
        }
        void StartShift(bool full)
        {
            if(full) ui.OnClickFullPatrol(); else ui.OnClickStart();
            EnterFlight();
        }
        void EnterFlight()
        {
            if(dawn && dawn.WaitingForStart) dawn.SkipOpening();
            ResumeTime();
            if(paper && paper.parent==root)
            {
                paper.SetParent(deskParent,false); paper.SetSiblingIndex(deskIndex);
                SetLayer(paper,deskParent.gameObject.layer);
                Center(paper,1090,650);
            }
            RestoreWorld();
            page=origin=Page.Flight;
            if(vr) Debug.Log("[OrbitXR] flight input restored");
            if(shell) shell.gameObject.SetActive(false);
        }
        void PauseFlight()
        {
            oldRate=Time.timeScale; oldPause=AudioListener.pause; stopped=true;
            Time.timeScale=0; AudioListener.pause=true;
            origin=Page.Pause;
            Show(Page.Pause);
        }
        void ResumeTime()
        {
            if(!stopped) return;
            stopped=false; Time.timeScale=oldRate; AudioListener.pause=oldPause;
        }
        void ResumeFlight()
        {
            if(!stopped) return;
            EnterFlight();
        }
        void Back()
        {
            if(page==Page.Flight)
            {
                // B4-02 single-layer Esc priority stack: dismiss only the topmost in-flight overlay.
                if(!stage4) stage4=FindObjectOfType<EVAStage4Controller>();
                if(stage4 && stage4.ReturnPromptOpen) { stage4.ContinueInspection(); return; }
                if(!recorder) recorder=FindObjectOfType<OrbitRecorder>();
                if(recorder && recorder.Aiming) { recorder.RequestCapture(); return; }
                if(desk && desk.WristUp) { desk.SetWristRaised(false); return; }
                if(desk && desk.HelpOpen) { desk.SetManual(false); return; }
                if(console && console.CloseActiveOverlay()) return;
                if(mission.IsMissionRunning && !mission.IsMissionComplete) PauseFlight();
            }
            else if(page==Page.Wake) { if(dawn) dawn.SkipOpening(); }
            else if(page==Page.Pause) ResumeFlight();
            else if(page==Page.Report)
            {
                var study=paper.GetComponentInChildren<OrbitReview>();
                if(study && study.gameObject.activeSelf) study.Close();
            }
            else if(page==Page.Home) Show(Page.Quit);
            else Show(origin);
        }

        // Desktop navigation uses the very same buttons as the mouse and XR.
        // Keep focus in a single column, including the offset start buttons.
        int focusRow=-1;
        bool previousNavigation;
        static readonly string[] HomeRows={"Btn_Start","Btn_ShortPatrol","Navigation/Guide","Navigation/Settings","Navigation/Exit"};
        static readonly string[] PauseRows={"Resume","Guide","Settings","ToHome"};
        static readonly string[] BookRows={"Next","Previous","Back"};
        static readonly string[] DecisionRows={"Cancel","Confirm"};
        void MoveFocus(Keyboard kb)
        {
            if(kb==null || !EventSystem.current || page==Page.Report || page==Page.Wake || vr) return;
            int v=kb.downArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame?1:
                kb.upArrowKey.wasPressedThisFrame?-1:0;
            int h=kb.rightArrowKey.wasPressedThisFrame?1:kb.leftArrowKey.wasPressedThisFrame?-1:0;
            bool submit=kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
            if(v==0 && h==0 && !submit) return;
            var group=page==Page.Home?home:page==Page.Pause?pause:page==Page.Controls?controls:page==Page.Settings?settings:confirm;
            var rows=group==home?HomeRows:group==pause?PauseRows:group==controls?BookRows:DecisionRows;
            int count=group==settings?prefs.Length+1:rows.Length;
            if(group==confirm && h!=0) v=h;
            if(focusRow<0) focusRow=v<0?count-1:0;
            else focusRow=(focusRow+v+count)%count;
            if(group==controls && h!=0) { Guide(h); return; }
            for(int i=0;i<count;i++)
            {
                string id=group==settings?(focusRow==prefs.Length?"Back":(h<0?"Less":"More")+focusRow):rows[focusRow];
                var item=group.Find(id);
                var button=item?item.GetComponent<Button>():null;
                if(button && button.isActiveAndEnabled && button.IsInteractable())
                {
                    EventSystem.current.SetSelectedGameObject(button.gameObject);
                    if(submit || h!=0 && group==settings && focusRow<prefs.Length)
                        ExecuteEvents.Execute(button.gameObject,new BaseEventData(EventSystem.current),ExecuteEvents.submitHandler);
                    return;
                }
                focusRow=(focusRow+(v<0?-1:1)+count)%count;
            }
        }

        void Update()
        {
            if(!ui || !eye) return;
            var kb=Keyboard.current;
            bool escape=kb!=null && kb.escapeKey.wasPressedThisFrame;
            bool button=false;
            if(vr)
            {
                var ctl=InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                button=(ctl.TryGetFeatureValue(Hand.primary2DAxisClick,out var down)&&down) ||
                    (ctl.TryGetFeatureValue(Hand.menuButton,out var menu)&&menu);
            }
            bool clicked=button&&!stickWasDown;
            stickWasDown=button;
            if(clicked && isolated && Vector3.Angle(eye.transform.forward,root.position-eye.transform.position)>48f)
                Anchor();
            else if(escape || clicked || page==Page.Wake && kb!=null && kb.spaceKey.wasPressedThisFrame) Back();
            if(isolated && !escape && !clicked) MoveFocus(kb);
            if(isolated)
            {
                if(!Mathf.Approximately(previousAspect,eye.aspect)) Resize();
                else if(!vr) root.SetPositionAndRotation(eye.transform.position+eye.transform.forward*1.45f,eye.transform.rotation);
                AnimatePages();
                if(vr && !clicked && !escape) UpdatePointers();
            }
        }
        void LateUpdate()
        {
            if(!ui || !mission) return;
            if(!isolated && page==Page.Flight && Application.platform==RuntimePlatform.Android)
                UpdateFlightPointers();
            if(mission.IsMissionComplete && ui.resultPanel.activeSelf && page!=Page.Report)
            {
                ResumeTime();
                origin=Page.Report;
                Show(Page.Report);
            }
            else if(page==Page.Report && !mission.IsMissionComplete && !ui.resultPanel.activeSelf) EnterFlight();
            else if(page==Page.Home && mission.IsMissionRunning) EnterFlight();
            // Gate state with visibility even for scene buttons bound directly to HoloUIManager.
            if(page==Page.Flight && ui.welcomePanel.activeSelf && !mission.IsMissionRunning) ShowHome();
        }
        void OnDisable()
        {
            ResumeTime();
            RestoreWorld();
            if(Current==this) Current=null;
        }
        void OnDestroy()
        {
            Application.onBeforeRender-=AlignBeamOrigins;
            foreach(var model in models) if(model) Destroy(model);
            foreach(var material in gripMaterials.Values) if(material) Destroy(material);
            if(flightMaterial) Destroy(flightMaterial);
            if(pointerMaterial) Destroy(pointerMaterial);
            if(panorama) Destroy(panorama);
            if(ambience) Destroy(ambience.clip);
            if(hoverSound) Destroy(hoverSound);
            if(touchSound) Destroy(touchSound);
        }
    }
}
