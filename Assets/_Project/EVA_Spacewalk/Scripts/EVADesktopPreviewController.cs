using System;
using System.Collections;
using System.Collections.Generic;
using SpaceStationVR.Dawn;
using SpaceStationVR.Integration;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 桌面试玩专用轻量原生 XRI 托持交互器：
    /// 走标准 XRInteractionManager 选择链路，保证 ZeroGProp.IsGrabbed、防呆插槽与成员 C/D 事件 100% 同步。
    /// </summary>
    public class EVADesktopHoldInteractor : XRBaseInteractor
    {
        private XRGrabInteractable desiredTarget;

        public XRGrabInteractable HeldInteractable => firstInteractableSelected as XRGrabInteractable;
        public override bool isHoverActive => false;
        public override bool isSelectActive => desiredTarget != null;

        public void SetDesiredTarget(XRGrabInteractable target)
        {
            desiredTarget = target;
        }

        public override void GetValidTargets(List<IXRInteractable> targets)
        {
            targets.Clear();
            if (desiredTarget != null) targets.Add(desiredTarget);
        }

        public override bool CanSelect(IXRSelectInteractable interactable)
        {
            return base.CanSelect(interactable) && desiredTarget != null && ReferenceEquals(interactable, desiredTarget);
        }
    }

    /// <summary>
    /// PC 桌面无头显试玩控制器（仅在未检测到运行中的 XR Display Subsystem 时自动激活）：
    /// - 真机 Pico Neo 3 或已连接 PCVR 头显时自动禁用，零冲突、不改动预制体资产；
    /// - 舱内支持真实 3D 微重力失重漂浮（WASD + E/Space 上浮 + Q/Ctrl 下潜 + 惯性滑行 + C 键制动 + 20 根蓝扶手点击飘靠）；
    /// - 支持左键直接抓取/托持/防呆插槽安装/轻放失重零件（电池匣、氧滤芯、太空水稻盒），并完整联动重启按钮与全息终端；
    /// - 同时完整支持 EVA 四阶段穿服、泄压、出舱、扶手跃迁、机械臂巡游与返舱快捷键。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVADesktopPreviewController : MonoBehaviour
    {
        readonly RaycastHit[] cabinWalls=new RaycastHit[48];

        bool OccludingWall(Ray ray,out RaycastHit first)
        {
            first=default;
            float nearest=interactMaxDistance+.001f;
            int count=Physics.RaycastNonAlloc(ray,cabinWalls,interactMaxDistance,1<<2,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=cabinWalls[i];
                if(!hit.collider || hit.distance>=nearest) continue;
                // The stand-off boxes describe helmet clearance around the projecting
                // rack. They do not block a gloved reach into the adjacent socket.
                var id=hit.collider.name;
                if(id=="Guard Power face" || id=="Guard Power hinge" || id=="Guard Air face") continue;
                nearest=hit.distance;
                first=hit;
            }
            return first.collider!=null;
        }

        private const int RaycastLayerMask = ~(1 << 2); // 忽略 Layer 2 (Ignore Raycast)，防止隐形防穿墙边界拦截点击

        [Header("玩家与相机引用")]
        [SerializeField] private Transform playerRig;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Transform cameraOffset;
        [SerializeField] private Transform leftControllerTransform;
        [SerializeField] private Transform rightControllerTransform;

        [Header("EVA 核心控制器")]
        [SerializeField] private EVASuitController suitController;
        [SerializeField] private EVAAirlockSequence airlockSequence;
        [SerializeField] private EVASpaceLocomotion spaceLocomotion;
        [SerializeField] private EVASafetyTether safetyTether;
        [SerializeField] private EVARoboticArmRide roboticArmRide;
        [SerializeField] private EVAInspectController inspectController;
        [SerializeField] private EVAAudioAtmosphere audioAtmosphere;

        [Header("桌面操控参数")]
        [SerializeField] private float mouseSensitivity = 0.18f;
        [SerializeField] private float arrowTurnSpeed = 85f;
        [SerializeField] private float indoorMoveSpeed = 2.0f;
        [SerializeField] private float sprintMultiplier = 1.6f;
        [SerializeField] private float interactMaxDistance = 26f;
        [SerializeField] private float propGrabMaxDistance = 1.45f;
        [SerializeField] private float desktopEyeHeight = 1.36144f;

        private bool isDesktopActive;
        private bool cursorLocked;
        private bool showHelpOverlay = false;
        private bool raisingWristHud;
        private float yaw;
        private float pitch;
        private Vector3 fallbackIndoorVel;

        private TrackedPoseDriver cachedPoseDriver;
        private ActionBasedController cachedLeftCtrl;
        private ActionBasedController cachedRightCtrl;
        private StationMicroGravityPlayer microGravityPlayer;
        private XRInteractionManager xrManager;
        private EVADesktopHoldInteractor desktopHoldInteractor;

        private Collider hoveredCollider;
        FlightKey focusedKey;
        Collider focusedPart;

        void Highlight(Collider part)
        {
            if(part==focusedPart) return;
            if(focusedKey) focusedKey.Focus(false);
            focusedPart=part;
            focusedKey=part?part.GetComponentInParent<FlightKey>():null;
            if(focusedKey) focusedKey.Focus(true);
        }

        public bool LastActionBlockedByReach { get; private set; }
        public string LastBlockReason { get; private set; } = "";
        public bool LastInsertAutoTurned { get; private set; }
        public bool LastInsertFailed { get; private set; }
        public float ReachMeters => PhysicalReach.DesktopReach;

        private FlightManual manual;
        public void SetManual(bool visible)
        {
            showHelpOverlay=visible;
            DrawManual();
        }

        private void DrawManual()
        {
            if(!mainCamera || !isDesktopActive) return;
            if(manual==null)
            {
                if(!showHelpOverlay && !cursorLocked) return;
                manual=new FlightManual(mainCamera);
            }
            bool outside=airlockSequence && airlockSequence.IsOutside;
            manual.Draw(showHelpOverlay,cursorLocked,hoveredCollider!=null,outside,
                suitController && suitController.IsHelmetOn,
                !outside && microGravityPlayer && microGravityPlayer.RealisticZeroGMode,HeldProp!=null);
        }

        public bool IsDesktopPreviewActive => isDesktopActive;
        public bool IsCursorLocked => cursorLocked;
        public bool WristUp => raisingWristHud;
        public bool HelpOpen => showHelpOverlay;
        public XRGrabInteractable HeldProp => desktopHoldInteractor != null ? desktopHoldInteractor.HeldInteractable : null;
        OrbitRecorder cachedRecorder;
        EVAStage4Controller cachedStage4;

        public void Bind(
            Transform rig,
            Camera cam,
            Transform camOffset,
            Transform leftCtrl,
            Transform rightCtrl,
            EVASuitController suit,
            EVAAirlockSequence airlock,
            EVASpaceLocomotion loco,
            EVASafetyTether tether,
            EVARoboticArmRide armRide,
            EVAInspectController inspect,
            EVAAudioAtmosphere audio)
        {
            playerRig = rig;
            mainCamera = cam;
            cameraOffset = camOffset;
            leftControllerTransform = leftCtrl;
            rightControllerTransform = rightCtrl;
            suitController = suit;
            airlockSequence = airlock;
            spaceLocomotion = loco;
            safetyTether = tether;
            roboticArmRide = armRide;
            inspectController = inspect;
            audioAtmosphere = audio;
        }

        private void Awake()
        {
            ResolveFallbackRefs();
        }

        private void Start()
        {
            ResolveFallbackRefs();

            // Android builds are headset-only. A late first frame must never let
            // the desktop driver disable head pose or either controller.
            if (Application.platform == RuntimePlatform.Android || IsActiveXRDisplayRunning())
            {
                isDesktopActive = false;
                enabled = false;
                return;
            }

            isDesktopActive = true;
            // Use the same Mouse device for the XRUI world canvas and the physical equipment.
            // Legacy bindings can read a different position and let one click reach both layers.
            var uiInput=FindObjectOfType<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>();
            if(uiInput)
            {
                uiInput.activeInputMode=UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule.ActiveInputMode.InputSystemActions;
                uiInput.enableMouseInput=true;
                uiInput.enableBuiltinActionsAsFallback=true;
            }
            if (StationMissionManager.Instance)
                StationMissionManager.Instance.OnMissionResetEvent.AddListener(HideHelp);

            if (mainCamera != null)
            {
                cachedPoseDriver = mainCamera.GetComponent<TrackedPoseDriver>();
                if (cachedPoseDriver != null) cachedPoseDriver.enabled = false;
                mainCamera.transform.localPosition = Vector3.zero;
                EnsureDesktopHoldInteractor();
            }

            if (cameraOffset != null && cameraOffset.localPosition.y < 0.5f)
            {
                var p = cameraOffset.localPosition;
                p.y = desktopEyeHeight;
                cameraOffset.localPosition = p;
            }

            if (leftControllerTransform != null)
            {
                cachedLeftCtrl = leftControllerTransform.GetComponent<ActionBasedController>();
                if (cachedLeftCtrl != null) cachedLeftCtrl.enableInputTracking = false;
            }
            if (rightControllerTransform != null)
            {
                cachedRightCtrl = rightControllerTransform.GetComponent<ActionBasedController>();
                if (cachedRightCtrl != null) cachedRightCtrl.enableInputTracking = false;
            }

            SyncYawFromRig();
            pitch = 0f;
            ApplyCameraPitch();

            if (airlockSequence != null)
            {
                airlockSequence.AirlockStateChanged += OnAirlockStateChanged;
            }
        }

        void HideHelp() { showHelpOverlay = false; manual?.Hide(); }

        private void OnDestroy()
        {
            if (StationMissionManager.Instance)
                StationMissionManager.Instance.OnMissionResetEvent.RemoveListener(HideHelp);
            if (airlockSequence != null)
            {
                airlockSequence.AirlockStateChanged -= OnAirlockStateChanged;
            }
            SetCursorLocked(false);
            if (desktopHoldInteractor != null)
            {
                ReleaseHeldProp(silent: true);
                Destroy(desktopHoldInteractor.gameObject);
            }
            manual?.Dispose();
        }

        private void OnDisable()
        {
            Highlight(null);
            HideHelp();
            SetCursorLocked(false);
        }

        private void OnAirlockStateChanged(EVAAirlockState state)
        {
            HideHelp();
            if (state == EVAAirlockState.OutsideEVA || state == EVAAirlockState.PressurizedIndoors)
            {
                ReleaseHeldProp(silent: true);
                fallbackIndoorVel = Vector3.zero;
                microGravityPlayer?.Brake();
                SyncYawFromRig();
                pitch = 0f;
                ApplyCameraPitch();
            }
        }

        private void ResolveFallbackRefs()
        {
            if (suitController == null) suitController = GetComponent<EVASuitController>();
            if (airlockSequence == null) airlockSequence = GetComponent<EVAAirlockSequence>();
            if (spaceLocomotion == null) spaceLocomotion = GetComponent<EVASpaceLocomotion>();
            if (safetyTether == null) safetyTether = GetComponent<EVASafetyTether>();
            if (roboticArmRide == null) roboticArmRide = GetComponent<EVARoboticArmRide>();
            if (inspectController == null) inspectController = GetComponent<EVAInspectController>();
            if (audioAtmosphere == null) audioAtmosphere = GetComponent<EVAAudioAtmosphere>();
            if (microGravityPlayer == null) microGravityPlayer = FindObjectOfType<StationMicroGravityPlayer>(true);
            if (xrManager == null) xrManager = FindObjectOfType<XRInteractionManager>(true);

            if (mainCamera == null) mainCamera = Camera.main;
            if (playerRig == null)
            {
                var rigGo = GameObject.Find("VR_Player_Rig");
                if (rigGo != null) playerRig = rigGo.transform;
            }
            if (cameraOffset == null && mainCamera != null)
            {
                cameraOffset = mainCamera.transform.parent;
            }
            if (leftControllerTransform == null && playerRig != null)
            {
                leftControllerTransform = FindDescendant(playerRig, "Left Controller");
            }
            if (rightControllerTransform == null && playerRig != null)
            {
                rightControllerTransform = FindDescendant(playerRig, "Right Controller");
            }
        }

        private void EnsureDesktopHoldInteractor()
        {
            if (desktopHoldInteractor != null || mainCamera == null) return;
            if (xrManager == null) xrManager = FindObjectOfType<XRInteractionManager>(true);
            if (xrManager == null) return;

            var holdGo = new GameObject("EVA_DesktopGrabHand");
            holdGo.hideFlags = HideFlags.DontSave;
            holdGo.transform.SetParent(mainCamera.transform, false);
            holdGo.transform.localPosition = new Vector3(0.34f, -0.245f, 0.705f);
            holdGo.transform.localRotation = Quaternion.Euler(8f, -18f, 0f);

            desktopHoldInteractor = holdGo.AddComponent<EVADesktopHoldInteractor>();
            desktopHoldInteractor.interactionManager = xrManager;
            desktopHoldInteractor.interactionLayers = InteractionLayerMask.GetMask("Default", "PowerPart", "LifePart", "BioPart");
            if (desktopHoldInteractor.interactionLayers.value == 0)
            {
                desktopHoldInteractor.interactionLayers = -1;
            }
            desktopHoldInteractor.attachTransform = holdGo.transform;
        }

        private static bool IsActiveXRDisplayRunning()
        {
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetInstances(displays);
            for (int i = 0; i < displays.Count; i++)
            {
                if (displays[i] != null && displays[i].running) return true;
            }
            return false;
        }

        private void SyncYawFromRig()
        {
            if (playerRig != null)
            {
                yaw = playerRig.eulerAngles.y;
            }
        }

        private void Update()
        {
            if (!isDesktopActive || playerRig == null || mainCamera == null) return;

            if (IsActiveXRDisplayRunning())
            {
                if (cachedPoseDriver != null) cachedPoseDriver.enabled = true;
                if (cachedLeftCtrl != null) cachedLeftCtrl.enableInputTracking = true;
                if (cachedRightCtrl != null) cachedRightCtrl.enableInputTracking = true;
                ReleaseHeldProp(silent: true);
                SetCursorLocked(false);
                isDesktopActive = false;
                enabled = false;
                return;
            }

#if UNITY_STANDALONE_WIN
            if (Application.isBatchMode && !OrbitPilot.Enabled) return;
#else
            if (Application.isBatchMode) return;
#endif

            // 若整局重置释放了托持物体，同步清理期望引用
            if (desktopHoldInteractor != null && desktopHoldInteractor.isSelectActive && desktopHoldInteractor.HeldInteractable == null)
            {
                desktopHoldInteractor.SetDesiredTarget(null);
            }

            if(OrbitMenu.Blocked) return;
            if (airlockSequence && airlockSequence.ChoosingReturn)
            {
                if (cursorLocked) ReleaseMenuCursor();
                UpdateHoverAndClick();
                Highlight(hoveredCollider);
                return;
            }
            HandleCursorLockKeys();
            HandleLookInput();
            if(OrbitTraverse.HasControl || airlockSequence && airlockSequence.CurrentState==EVAAirlockState.Transitioning) return;
            HandleMoveInput();
            HandleHotkeys();
            UpdateHoverAndClick();
            Highlight(hoveredCollider);
        }

        private void LateUpdate()
        {
            if (!isDesktopActive || mainCamera == null) return;
            UpdateDesktopControllerPoses();
            DrawManual();
        }

        private void HandleCursorLockKeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.tabKey.wasPressedThisFrame)
            {
                SetCursorLocked(!cursorLocked);
                Debug.Log(cursorLocked ? "已进入自由视角（晃动鼠标转头，Tab 退出）" : "已恢复鼠标指针模式（按住右键拖动转头）");
            }
            // Esc is owned exclusively by OrbitMenu's layered context stack (B4-02), preventing double-triggers.

            if (kb.hKey.wasPressedThisFrame)
            {
                showHelpOverlay = !showHelpOverlay;
            }

            // B4-02: single unified V handler with strict mutual exclusion and modal/viewfinder guards.
            if (kb.vKey.wasPressedThisFrame && !OrbitService.PointerCaptured)
            {
                if (!cachedRecorder) cachedRecorder = FindObjectOfType<OrbitRecorder>();
                if (cachedRecorder && cachedRecorder.Aiming) return;
                bool isOutside = airlockSequence != null && airlockSequence.IsOutside;
                if (suitController != null && suitController.IsHelmetOn)
                {
                    SetWristRaised(!raisingWristHud);
                }
                else if (!isOutside && microGravityPlayer != null)
                {
                    microGravityPlayer.RealisticZeroGMode = !microGravityPlayer.RealisticZeroGMode;
                    Debug.Log(microGravityPlayer.RealisticZeroGMode
                        ? "已切换：真实微重力·扶手/蹬壁借力模式（点蓝扶手抓拉，Space 蹬壁弹射）"
                        : "已切换：自由漫游演示模式（WASD/E/Q 全向自由漂浮）");
                }
            }
        }

        public void SetWristRaised(bool raised)
        {
            raisingWristHud = raised && suitController && suitController.IsHelmetOn &&
                (!airlockSequence || (!airlockSequence.ReturningToPort &&
                 airlockSequence.CurrentState != EVAAirlockState.Transitioning));
            if (raisingWristHud && cursorLocked) ReleaseMenuCursor();
            var wristHud = FindObjectOfType<EVAWristAndHelmetHUD>();
            if (wristHud != null) wristHud.SetWristRaised(raisingWristHud);
            Debug.Log(raisingWristHud ? "已抬起左手腕清单面板（可直接左键点击按钮）" : "已放下左手腕清单面板");
        }

        public void SetMenuMode(bool entering, bool restoreLook=false)
        {
            if(!isDesktopActive) return;
            if(entering)
            {
                HideHelp();
                Highlight(null);
                hoveredCollider=null;
                fallbackIndoorVel=Vector3.zero;
            }
            SetCursorLocked(!entering && restoreLook);
        }
        public void ResetViewForShift()
        {
            if(!isDesktopActive) return;
            SyncYawFromRig();
            pitch=0;
            ApplyCameraPitch();
            fallbackIndoorVel=Vector3.zero;
        }

        public void ReleaseMenuCursor() => SetCursorLocked(false);

        private void SetCursorLocked(bool locked)
        {
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        bool followGlove;
        public void BeginGloveView() { followGlove=isDesktopActive; }
        public void FrameGlove(Vector3 direction,float dt)
        {
            if (!followGlove || !isDesktopActive || OrbitMenu.Blocked || dt<=0f || direction.sqrMagnitude<.001f) return;
            // The camera eases along the arm on desktop. A manual look immediately
            // takes precedence for the remainder of this stroke. Never used for XR.
            float targetYaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
            float targetPitch=-Mathf.Asin(Mathf.Clamp(direction.normalized.y,-1,1))*Mathf.Rad2Deg;
            float follow=1-Mathf.Exp(-6.2f*dt);
            yaw+=Mathf.Clamp(Mathf.DeltaAngle(yaw,targetYaw)*follow,-118f*dt,118f*dt);
            pitch+=Mathf.Clamp((Mathf.Clamp(targetPitch,-78f,76f)-pitch)*follow,-87f*dt,87f*dt);
            playerRig.rotation=Quaternion.Euler(0,yaw,0);
            ApplyCameraPitch();
        }

        private void HandleLookInput()
        {
            float deltaYaw = 0f;
            float deltaPitch = 0f;

            var mouse = Mouse.current;
            if (mouse != null && !OrbitService.PointerCaptured && (cursorLocked || mouse.rightButton.isPressed))
            {
                Vector2 delta = mouse.delta.ReadValue();
                deltaYaw += delta.x * mouseSensitivity * OrbitMenu.Sensitivity;
                deltaPitch -= delta.y * mouseSensitivity * OrbitMenu.Sensitivity;
            }

            var kb = Keyboard.current;
            if (kb != null)
            {
                float dt = Time.unscaledDeltaTime;
                if (kb.leftArrowKey.isPressed) deltaYaw -= arrowTurnSpeed * dt;
                if (kb.rightArrowKey.isPressed) deltaYaw += arrowTurnSpeed * dt;
                if (kb.upArrowKey.isPressed) deltaPitch -= arrowTurnSpeed * dt;
                if (kb.downArrowKey.isPressed) deltaPitch += arrowTurnSpeed * dt;
            }

            if (Mathf.Abs(deltaYaw) > 1e-4f || Mathf.Abs(deltaPitch) > 1e-4f)
            {
                followGlove=false;
                yaw = (yaw + deltaYaw) % 360f;
                pitch = Mathf.Clamp(pitch + deltaPitch, -85f, 87f);
                playerRig.rotation = Quaternion.Euler(0f, yaw, 0f);
                ApplyCameraPitch();
            }
        }

        private void ApplyCameraPitch()
        {
            if (mainCamera != null)
            {
                mainCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        private void HandleMoveInput()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            bool isOutside = airlockSequence != null && airlockSequence.IsOutside;
            if (isOutside && roboticArmRide != null && roboticArmRide.IsRiding) return;
            if (isOutside && spaceLocomotion != null && spaceLocomotion.IsJetpackEnabled) return;

            if (!cachedRecorder) cachedRecorder = FindObjectOfType<OrbitRecorder>();
            bool spaceBlocked = OrbitService.PointerCaptured || (cachedRecorder && cachedRecorder.Aiming);

            if (isOutside && safetyTether && safetyTether.IsReeling) return;
            if (isOutside && spaceLocomotion)
            {
                if (kb.cKey.wasPressedThisFrame) { spaceLocomotion.SettleAtRail(); return; }
                if (!spaceBlocked && kb.spaceKey.wasPressedThisFrame && OrbitTraverse.Current && OrbitTraverse.Current.PushOff()) return;
            }
            // C 键：舱内抓稳制动（瞬间消掉失重滑行惯性）
            if (!isOutside && kb.cKey.wasPressedThisFrame)
            {
                microGravityPlayer?.Brake();
                fallbackIndoorVel = Vector3.zero;
                Debug.Log("已抓稳制动（零速度悬停）");
                return;
            }

            // 真实微重力模式：Space 键执行"蹬壁 / 推扶手借力弹射"（B4-02：统一语义，不再兼做上浮）
            bool realisticMode = !isOutside && microGravityPlayer != null && microGravityPlayer.RealisticZeroGMode;
            if (!spaceBlocked && realisticMode && kb.spaceKey.wasPressedThisFrame)
            {
                if (microGravityPlayer.TryPushOffLaunch(mainCamera.transform.forward))
                {
                    audioAtmosphere?.PlayBoneConductionTap(null, 0.25f, 0.08f);
                    Debug.Log("已借力蹬壁/推扶手弹射！靠惯性飘行，点蓝扶手或按 C 制动");
                }
                else
                {
                    Debug.Log("当前失重悬空无支点 · 请左键点击蓝色扶手抓拉借力（或按 V 切自由模式）");
                }
            }

            float forward = 0f;
            float strafe = 0f;
            float vertical = 0f;
            if (kb.wKey.isPressed) forward += 1f;
            if (kb.sKey.isPressed) forward -= 1f;
            if (kb.dKey.isPressed) strafe += 1f;
            if (kb.aKey.isPressed) strafe -= 1f;
            if (kb.eKey.isPressed) vertical += 1f;
            if (kb.qKey.isPressed || kb.leftCtrlKey.isPressed) vertical -= 1f;

            bool hasInput = Mathf.Abs(forward) > 1e-3f || Mathf.Abs(strafe) > 1e-3f || Mathf.Abs(vertical) > 1e-3f;
            float boost = (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed) ? sprintMultiplier : 1f;

            // 舱内：全 3D 微重力失重漂浮（抬头按 W 会顺视线自然上浮，E/Space 上浮，Q/Ctrl 下潜，带惯性滑行）
            if (!isOutside)
            {
                Vector3 moveDir = Vector3.zero;
                if (hasInput)
                {
                    Transform basis = mainCamera.transform;
                    moveDir = basis.forward * forward + basis.right * strafe + Vector3.up * vertical;
                    if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
                }

                if (microGravityPlayer != null)
                {
                    if (hasInput)
                    {
                        microGravityPlayer.ApplyIndoorThrust(moveDir, boost, Time.deltaTime);
                    }
                }
                else
                {
                    // TestScene_EVA 无 StationMicroGravityPlayer 时的内置轻量失重滑行兜底
                    float dt = Time.deltaTime;
                    if (hasInput)
                    {
                        fallbackIndoorVel += moveDir * (3.0f * boost * dt);
                        float maxS = indoorMoveSpeed * boost;
                        if (fallbackIndoorVel.magnitude > maxS) fallbackIndoorVel = fallbackIndoorVel.normalized * maxS;
                    }
                    else if (fallbackIndoorVel.sqrMagnitude > 1e-5f)
                    {
                        fallbackIndoorVel *= Mathf.Exp(-1.5f * dt);
                        if (fallbackIndoorVel.sqrMagnitude < 0.0004f) fallbackIndoorVel = Vector3.zero;
                    }

                    if (fallbackIndoorVel.sqrMagnitude > 1e-5f)
                    {
                        playerRig.position = StationMicroGravityPlayer.ClampIndoorRigPosition(
                            playerRig.position + fallbackIndoorVel * dt);
                    }
                }
            }
        }

        private bool CanReachAirlock(Transform anchor, string what)
        {
            if (IsAirlockAnchorInReach(anchor)) return true;
            Debug.Log("离得太远：先走近" + what + "再操作");
            return false;
        }

        /// <summary>只做距离判定、不弹提示；测试与热键共用同一规则。</summary>
        public bool IsAirlockAnchorInReach(Transform anchor)
        {
            if (anchor == null) return true;
            var eye = mainCamera ? mainCamera.transform : transform;
            return Vector3.Distance(eye.position, anchor.position) <= PhysicalReach.DesktopReach + .12f;
        }

        public bool TryEquipSuitHotkey()
        {
            if (suitController == null || !CanReachAirlock(airlockSequence ? airlockSequence.InteriorReturnPoint : null, "整备架")) return false;
            suitController.EquipSuit();
            Debug.Log("已穿戴飞天舱外服躯干（按 2 佩戴头盔）");
            return true;
        }

        public bool TryEquipHelmetHotkey()
        {
            if (suitController == null || !CanReachAirlock(airlockSequence ? airlockSequence.InteriorReturnPoint : null, "整备架")) return false;
            suitController.EquipHelmet();
            Debug.Log("已佩戴头盔并气密锁紧（按 3 开始泄压，G 开合镀金镜）");
            return true;
        }

        public bool TryDepressurizeHotkey()
        {
            if (airlockSequence == null || !CanReachAirlock(airlockSequence.DepressurizeButtonTransform, "气闸按钮")) return false;
            if (airlockSequence.TryStartDepressurize())
            {
                Debug.Log("节点气闸开始泄压（3.5 秒后按 4 或点击爬梯出舱）");
                return true;
            }
            Debug.Log(airlockSequence.StatusBanner);
            return false;
        }

        public bool TryExitHotkey()
        {
            if (airlockSequence == null || !CanReachAirlock(airlockSequence.InteriorReturnPoint, "气闸爬梯")) return false;
            if (airlockSequence.RequestLadder())
            {
                Debug.Log("正在穿越天顶气闸进入太空舱外...");
                return true;
            }
            Debug.Log(airlockSequence.StatusBanner);
            return false;
        }

        public bool TryQuickEvaHotkey()
        {
            if (airlockSequence == null || !CanReachAirlock(airlockSequence.DepressurizeButtonTransform, "气闸控制台")) return false;
            airlockSequence.StartQuickEVADemo();
            Debug.Log("一键快速穿盔泄压出舱中...");
            return true;
        }

        private void HandleHotkeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            // X 键：松手轻放当前抓取的维修零件
            if (kb.xKey.wasPressedThisFrame && HeldProp != null)
            {
                ReleaseHeldProp(silent: false);
                return;
            }

            // M 键：快速开始主线巡检任务（若尚未启动）
            if (kb.mKey.wasPressedThisFrame)
            {
                var mission = StationMissionManager.Instance;
                var holo = FindObjectOfType<HoloUIManager>(true);
                if (holo != null && mission != null && !mission.IsMissionRunning)
                {
                    holo.OnClickFullPatrol();
                    Debug.Log("空间站主线巡检任务已启动！请按任务单从储物柜、生保柜和实验舱取件");
                }
                else if (mission != null && !mission.IsMissionRunning)
                {
                    mission.StartMission();
                    Debug.Log("空间站主线巡检任务已启动！");
                }
                else if (mission != null && mission.IsMissionRunning)
                {
                    Debug.Log("巡检任务正在进行中（已修复 " + mission.FixedCount + "/3）");
                }
                return;
            }

            if (kb.digit1Key.wasPressedThisFrame) TryEquipSuitHotkey();
            else if (kb.digit2Key.wasPressedThisFrame) TryEquipHelmetHotkey();
            else if (kb.digit3Key.wasPressedThisFrame) TryDepressurizeHotkey();
            else if (kb.digit4Key.wasPressedThisFrame) TryExitHotkey();
            else if (kb.fKey.wasPressedThisFrame)
            {
                if (airlockSequence && airlockSequence.IsOutside)
                {
                    if(OrbitTraverse.Current) OrbitTraverse.Current.ApproachDock();
                }
                else TryQuickEvaHotkey();
            }
            else if (kb.rKey.wasPressedThisFrame && roboticArmRide != null)
            {
                if (airlockSequence != null && airlockSequence.IsOutside)
                {
                    var s4 = FindObjectOfType<EVAStage4Controller>();
                    if (s4 != null) s4.ToggleTourFromShortcut();
                }
            }
            else if (kb.bKey.wasPressedThisFrame && safetyTether != null)
            {
                if (airlockSequence != null && airlockSequence.IsOutside)
                {
                    safetyTether.ReelBackToAirlock();
                    if (safetyTether.IsReeling) Debug.Log("安全系绳收绳中，正在平缓返回天顶气闸口...");
                }
                else
                {
                    Debug.Log("当前位于舱内，无需收绳");
                }
            }
            else if (kb.tKey.wasPressedThisFrame && airlockSequence != null)
            {
                if (airlockSequence.IsOutside)
                {
                    airlockSequence.RequestNormalReturn();
                }
                else if (airlockSequence.CurrentState == EVAAirlockState.PressurizedIndoors &&
                    suitController != null && suitController.IsSuitWorn)
                {
                    SetWristRaised(false);
                    suitController.UnequipAll();
                    Debug.Log("已脱下宇航服，恢复舱内常服状态");
                }
            }
        }

        // ------------------------------------------------------------------
        // 桌面端零件抓取、防呆入槽与轻放（原生 XRI 链路）
        // ------------------------------------------------------------------

        public bool TryDesktopGrabProp(XRGrabInteractable grab)
        {
            if (grab == null) return false;
            EnsureDesktopHoldInteractor();
            if (desktopHoldInteractor == null || xrManager == null) return false;

            if (HeldProp != null && HeldProp != grab)
            {
                ReleaseHeldProp(silent: true);
            }

            // 如果零件当前插在未修复的插槽里，先从插槽拔出；已修复则锁定不动
            var zg = grab.GetComponent<ZeroGProp>();
            if (zg != null && zg.IsInserted)
            {
                var selectors = grab.interactorsSelecting;
                for (int i = selectors.Count - 1; i >= 0; i--)
                {
                    if (selectors[i] is XRSocketInteractor sock)
                    {
                        var st = sock.GetComponentInParent<RepairStation>();
                        if (st != null && st.HasRepairedThisRound)
                        {
                            Debug.Log(GetStationDisplayName(st) + " 已修复锁定，无需拔出");
                            return false;
                        }
                        xrManager.SelectExit(sock, (IXRSelectInteractable)grab);
                    }
                }
            }

            if (StationOps.Instance)
                foreach(var st in StationOps.Instance.Stations)
                    if(st.prop==grab.transform)
                        desktopHoldInteractor.transform.localRotation=Quaternion.Euler(8, 26,-9)*OrbitObservatory.PresentRotation(st);
            desktopHoldInteractor.SetDesiredTarget(grab);
            xrManager.SelectEnter((IXRSelectInteractor)desktopHoldInteractor, (IXRSelectInteractable)grab);

            Debug.Log("已抓取 " + GetPropDisplayName(grab.name) + "（对准对应工位插槽按左键安装，按 X 松手轻放）");
            return HeldProp == grab;
        }

        public bool TryInsertHeldPropIntoSocket(XRSocketInteractor socket)
        {
            var held = HeldProp;
            LastInsertAutoTurned = false;
            LastInsertFailed = false;
            if (held == null || socket == null || xrManager == null) return false;

            // 使用真实交互层位掩码执行成员 B 同款防呆检查
            bool compatible = (socket.interactionLayers.value & held.interactionLayers.value) != 0;
            if (!compatible)
            {
                Debug.Log("防呆拦截：" + GetPropDisplayName(held.name) + " 与 " + GetSocketDisplayName(socket.name) + " 不匹配！");
                return false;
            }

            if (socket.hasSelection)
            {
                Debug.Log(GetSocketDisplayName(socket.name) + " 已有零件就位");
                return false;
            }

            Transform attach = socket.attachTransform != null ? socket.attachTransform : socket.transform;
            float angle = Quaternion.Angle(held.transform.rotation, attach.rotation);
            if (angle > 110f)
            {
                // 桌面没有旋转输入：自动转正并继续插入，避免“点了很多次一直放不进去”。
                held.transform.rotation = attach.rotation;
                var turnBody = held.GetComponent<Rigidbody>();
                if (turnBody != null) turnBody.rotation = attach.rotation;
                LastInsertAutoTurned = true;
                Debug.Log("装反了：已自动转正，插入中…");
            }

            var oldPos = held.transform.position;
            var oldRot = held.transform.rotation;
            // 只清站点自己的临时锁槽；其它原因禁用的插槽保持禁用，交给下面的校验回退。
            var ops = FindObjectOfType<StationOps>();
            if (ops) ops.ClearSocketSuppression(socket);

            // 先从桌面手松开，贴合锚点并清零速度，再交由原生 XRSocketInteractor 吸附
            ReleaseHeldProp(silent: true);

            var rb = held.GetComponent<Rigidbody>();
            held.transform.SetPositionAndRotation(attach.position, attach.rotation);
            if (rb != null && !rb.isKinematic)
            {
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            xrManager.SelectEnter((IXRSelectInteractor)socket, (IXRSelectInteractable)held);

            if (!socket.hasSelection || socket.firstInteractableSelected == null ||
                socket.firstInteractableSelected.transform != held.transform)
            {
                // 插槽没接收：零件回手，保留重试能力，不留在插槽里造成“卡住”。
                held.transform.SetPositionAndRotation(oldPos, oldRot);
                if (rb != null && !rb.isKinematic)
                {
                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                desktopHoldInteractor.SetDesiredTarget(held);
                xrManager.SelectEnter((IXRSelectInteractor)desktopHoldInteractor, (IXRSelectInteractable)held);
                LastInsertFailed = true;
                Debug.Log("插槽没有接收，靠近一点再试（零件已回到手中）");
                return false;
            }

            var mission = StationMissionManager.Instance;
            bool full = mission != null && mission.FullPatrol;
            Debug.Log("已插入 " + GetSocketDisplayName(socket.name) + (full ? "！按红色按钮合闸" : "！按红色按钮重启"));
            return true;
        }

        public void ReleaseHeldProp(bool silent)
        {
            if (desktopHoldInteractor == null) return;
            var held = desktopHoldInteractor.HeldInteractable;
            desktopHoldInteractor.SetDesiredTarget(null);

            if (held != null && xrManager != null && desktopHoldInteractor.IsSelecting((IXRSelectInteractable)held))
            {
                bool prevThrow = held.throwOnDetach;
                held.throwOnDetach = false;
                xrManager.SelectExit((IXRSelectInteractor)desktopHoldInteractor, (IXRSelectInteractable)held);
                if (isActiveAndEnabled && gameObject.activeInHierarchy)
                {
                    StartCoroutine(RestorePropAfterGentleRelease(held, prevThrow));
                }
                else
                {
                    held.throwOnDetach = prevThrow;
                }

                if (!silent)
                {
                    Debug.Log("已松手轻放 " + GetPropDisplayName(held.name) + "（失重原地悬浮）");
                }
            }
        }

        private IEnumerator RestorePropAfterGentleRelease(XRGrabInteractable grab, bool prevThrow)
        {
            yield return null;
            if (grab != null)
            {
                grab.throwOnDetach = prevThrow;
                var rb = grab.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = UnityEngine.Random.onUnitSphere * 0.12f;
                }
            }
        }

        // ------------------------------------------------------------------
        // 悬停提示与鼠标左键交互派发
        // ------------------------------------------------------------------

        private void UpdateHoverAndClick()
        {
            hoveredCollider = null;

            var mouse = Mouse.current;
            if (mouse == null) return;

            bool pointerOverUi = !cursorLocked && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (pointerOverUi) return;

            Ray ray = cursorLocked
                ? mainCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : mainCamera.ScreenPointToRay(mouse.position.ReadValue());

            var held = HeldProp;
            bool hasHit = ResolveRayHit(ray, held, out RaycastHit chosenHit, out Collider chosenCollider);

            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (hasHit && chosenCollider != null)
                {
                    TriggerDesktopInteract(chosenCollider, chosenHit.distance, held);
                }
                else if (held != null)
                {
                    Debug.Log("请对准工位插槽左键插入，或按 X 键在原地轻放零件");
                }
            }
        }

        /// <summary>与鼠标左键完全相同的射线命中选择：隔墙校验、遮挡跳过、提示生成。</summary>
        private bool ResolveRayHit(Ray ray, XRGrabInteractable held, out RaycastHit chosenHit, out Collider chosenCollider)
        {
            chosenHit = default;
            chosenCollider = null;
            var hits = Physics.RaycastAll(ray, interactMaxDistance, RaycastLayerMask, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            // 舱内隔墙遮挡校验：允许点到贴墙安装的扶手/按钮（+0.09m 容差），但严禁隔墙点穿到隔壁舱室
            float wallOccludeDist = interactMaxDistance;
            bool isOutsideNow = airlockSequence != null && airlockSequence.IsOutside;
            if (!isOutsideNow && OccludingWall(ray,out RaycastHit wallHit))
            {
                wallOccludeDist = wallHit.distance + 0.09f;
                // 气闸控制台自身的台体不算“隔墙”：按钮嵌在面板后面，必须允许点到。
                var ancestor = wallHit.collider.transform;
                while (ancestor != null)
                {
                    if (ancestor.name.IndexOf("AirlockConsole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ancestor.name.IndexOf("EVA_Btn_", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        wallOccludeDist = interactMaxDistance;
                        break;
                    }
                    ancestor = ancestor.parent;
                }
            }

            Collider switchCol = null;
            RaycastHit switchHit = default;
            bool modal = airlockSequence && airlockSequence.ChoosingReturn;
            Collider ambientCol = null;
            RaycastHit ambientHit = default;
            Collider insertedCol = null;
            RaycastHit insertedHit = default;
            string insertedDesc = null;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].distance > wallOccludeDist) break;
                var col = hits[i].collider;
                if (col == null) continue;
                if (modal && !airlockSequence.IsReturnChoice(col.transform)) continue;
                // The suit moves in LateUpdate. Its switch collider may still be
                // at the previous pose during a turn. Prefer a reachable work
                // control behind it, keeping the actual chest switch clickable.
                if (suitController && suitController.IsJetpackSwitch(col))
                {
                    if (isOutsideNow && !switchCol) { switchCol = col; switchHit = hits[i]; }
                    continue;
                }
                if (switchCol && hits[i].distance > PhysicalReach.DesktopReach &&
                    !col.GetComponentInParent<EVAHandrail>()) continue;
                // 跳过手里正拿着的零件自身，避免挡住前方插槽
                if (held != null && col.transform.IsChildOf(held.transform)) continue;

                // 空手时插槽本身不是操作目标，继续找后面的红钮/手柄。
                if (held == null && col.GetComponentInParent<XRSocketInteractor>() != null) continue;
                string desc = DescribeInteractable(col, hits[i].distance, held);
                if (string.IsNullOrEmpty(desc)) continue;
                // 已入槽的零件不应挡住后面的红钮/手柄：先记下，继续找真正目标。
                var zg = col.GetComponentInParent<ZeroGProp>();
                if (zg != null && zg.IsInserted)
                {
                    if (insertedCol == null) { insertedCol = col; insertedHit = hits[i]; insertedDesc = desc; }
                    continue;
                }
                // 漂浮装饰件不应挡住后面的插槽/按钮/零件：先记下，继续找真正的交互目标。
                if (col.GetComponentInParent<StationAmbientZeroGProp>() != null)
                {
                    if (ambientCol == null) { ambientCol = col; ambientHit = hits[i]; }
                    continue;
                }
                hoveredCollider = col;
                chosenHit = hits[i];
                chosenCollider = col;
                return true;
            }
            if (switchCol)
            {
                hoveredCollider = chosenCollider = switchCol;
                chosenHit = switchHit;
                return true;
            }
            if (insertedCol != null)
            {
                hoveredCollider = insertedCol;
                chosenHit = insertedHit;
                chosenCollider = insertedCol;
                return true;
            }
            if (ambientCol != null)
            {
                hoveredCollider = ambientCol;
                chosenHit = ambientHit;
                chosenCollider = ambientCol;
                return true;
            }
            return false;
        }

        /// <summary>测试/辅助入口：按屏幕坐标走一次真实的射线命中与交互分发（与鼠标左键同一路径）。</summary>
        public bool TryDispatchRay(Vector2 screenPoint)
        {
            if (!mainCamera) return false;
            var held = HeldProp;
            if (!ResolveRayHit(mainCamera.ScreenPointToRay(screenPoint), held, out RaycastHit hit, out Collider col)) return false;
            TriggerDesktopInteract(col, hit.distance, held);
            return true;
        }

        /// <summary>测试/辅助入口：把屏幕中心对准某个世界坐标后左键分发。</summary>
        public bool TryAimAndDispatch(Vector3 worldPoint)
        {
            if (!mainCamera) return false;
            return TryDispatchRay(mainCamera.WorldToScreenPoint(worldPoint));
        }

        public bool TryDispatchViewportCenter()
        {
            if (!mainCamera) return false;
            return TryDispatchRayRay(mainCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)));
        }

        private bool TryDispatchRayRay(Ray ray)
        {
            var held = HeldProp;
            if (!ResolveRayHit(ray, held, out RaycastHit hit, out Collider col)) return false;
            TriggerDesktopInteract(col, hit.distance, held);
            return true;
        }

        public Collider HoveredColliderForTests => hoveredCollider;

        bool IsArmDockTarget(Collider col)
        {
            if (col == null) return false;
            var rail = col.GetComponentInParent<EVAHandrail>();
            if (rail != null && rail.Role == EVAHandrailRole.RoboticArmMount) return true;
            if (!cachedStage4) cachedStage4 = FindObjectOfType<EVAStage4Controller>();
            if (cachedStage4 != null && cachedStage4.ArmDockControl != null)
            {
                var dockGroup = cachedStage4.ArmDockControl.parent;
                if (dockGroup != null && col.transform.IsChildOf(dockGroup)) return true;
            }
            return false;
        }

        // B4-03: near 08 rail, primary Left Click on the arm dock target initiates hand-over without F.
        // Strictly rejected when outside 08 rail range, while direct-climbing, or when aiming elsewhere.
        bool CanContextDockFrom08(Collider col)
        {
            if (airlockSequence == null || !airlockSequence.IsOutside) return false;
            if (OrbitTraverse.Current == null || !OrbitTraverse.Current.NearDockRail || OrbitTraverse.Current.AtDockPanel) return false;
            if (OrbitTraverse.HasControl) return false;
            if (spaceLocomotion != null && spaceLocomotion.IsClimbing) return false;
            if (safetyTether != null && safetyTether.IsReeling) return false;
            if (roboticArmRide != null && roboticArmRide.IsRiding) return false;
            if (!cachedStage4) cachedStage4 = FindObjectOfType<EVAStage4Controller>();
            if (cachedStage4 == null || cachedStage4.ArmLocked) return false;
            return IsArmDockTarget(col);
        }

        private string DescribeInteractable(Collider col, float dist, XRGrabInteractable held)
        {
            if (col == null) return null;

            if (CanContextDockFrom08(col))
                return "左键停靠：借力靠拢机械臂脚限位器";

            // 1. 手里正拿着维修零件时，优先识别插槽与工位
            if (held != null)
            {
                var sock = ResolveSocketFromCollider(col);
                if (sock != null && dist <= PhysicalReach.DesktopReach + .2f)
                {
                    bool compatible = (sock.interactionLayers.value & held.interactionLayers.value) != 0;
                    return compatible
                        ? ("左键插入：" + GetPropDisplayName(held.name) + " → " + GetSocketDisplayName(sock.name))
                        : ("防呆提示：" + GetPropDisplayName(held.name) + " 不匹配 " + GetSocketDisplayName(sock.name));
                }
            }

            // 2. EVA 扶手（气闸爬梯 / 12 根舱外金色扶手 / 机械臂脚限位 / 返舱口）
            var handrail = col.GetComponentInParent<EVAHandrail>();
            if (handrail != null)
            {
                bool isOutside = airlockSequence != null && airlockSequence.IsOutside;
                switch (handrail.Role)
                {
                    case EVAHandrailRole.AirlockLadder:
                        return isOutside ? null : "左键点击：攀爬天顶爬梯出舱";
                    case EVAHandrailRole.ExteriorHandrail:
                        return isOutside ? ("左键抓住，交替借力  " + handrail.DisplayLabel) : null;
                    case EVAHandrailRole.RoboticArmMount:
                        return isOutside ? "左键点击：登上天和机械臂外景巡游" : null;
                    case EVAHandrailRole.AirlockReturn:
                        return isOutside ? "左键点击：从天顶气闸口返舱复压" : null;
                }
            }

            // 3. 舱内 20 根天和蓝色扶手（抓稳飘靠）
            var interiorRail = col.GetComponentInParent<StationInteriorHandrail>();
            if (interiorRail != null && (airlockSequence == null || !airlockSequence.IsOutside))
            {
                return "左键借力：平滑飘靠至 " + interiorRail.DisplayLabel;
            }

            // 4. EVA 专属交互节点
            string matched = FindNamedAncestor(col.transform,
                "EVA_Suit_Equip_Trigger", "EVA_Suit_Display",
                "EVA_Helmet_Grab_Attach", "EVA_Helmet_Prop",
                "EVA_Btn_Depressurize", "EVA_Btn_Repressurize", "EVA_Btn_QuickEVA",
                "EVA_ExtInspect_Thermal", "Solar_Gimbal_Port", "EVA_Jetpack_Switch");

            switch (matched)
            {
                case "EVA_Suit_Equip_Trigger":
                case "EVA_Suit_Display":
                    return (suitController != null && !suitController.IsSuitWorn) ? "左键点击：穿戴飞天舱外服" : null;
                case "EVA_Helmet_Grab_Attach":
                case "EVA_Helmet_Prop":
                    return (suitController != null && !suitController.IsHelmetOn) ? "左键点击：佩戴航天头盔" : null;
                case "EVA_Btn_Depressurize":
                    return "左键点击：气闸泄压（降至 0 kPa）";
                case "EVA_Btn_Repressurize":
                    return "左键点击：气闸复压 / 返舱复压";
                case "EVA_Btn_QuickEVA":
                    // 工作人员专用：普通玩家的射线直接穿透到后面的正式按钮。
                    return (airlockSequence != null && airlockSequence.StaffMode)
                        ? "左键点击：10 秒一键快速穿盔出舱（工作人员）" : null;
                case "EVA_ExtInspect_Thermal":
                    return (airlockSequence != null && airlockSequence.IsOutside) ? "左键点击：打开并检查穹顶隔热盖板" : null;
                case "Solar_Gimbal_Port":
                    return (airlockSequence != null && airlockSequence.IsOutside) ? "左键点击：核查太阳翼供电根部" : null;
                case "EVA_Jetpack_Switch":
                    return (airlockSequence != null && airlockSequence.IsOutside) ? "左键点击：开关 MMU 冷气喷气背包" : null;
            }

            // 5. 失重可抓取维修零件（ZeroGProp / XRGrabInteractable）
            if (held == null)
            {
                var grab = col.GetComponentInParent<XRGrabInteractable>();
                if (grab != null && grab.enabled && dist <= propGrabMaxDistance)
                {
                    var zg = grab.GetComponent<ZeroGProp>();
                    if (zg != null && zg.IsInserted)
                    {
                        var st = FindStationHolding(grab);
                        if (st != null && st.HasRepairedThisRound) return null;
                        return "左键拔出：" + GetPropDisplayName(grab.name);
                    }
                    return "左键抓取：" + GetPropDisplayName(grab.name);
                }
            }

            // 5b. 舱内失重周边物件（水球 / 签字笔 / 饮水袋 / 扳手 / 飘带：轻拨互动体验失重）
            var ambientProp = col.GetComponentInParent<StationAmbientZeroGProp>();
            if (ambientProp != null && dist <= 5.5f)
            {
                return "左键轻拨：" + ambientProp.DisplayName + "（微重力失重互动）";
            }

            // 6. 维修工位重启按钮或其他 XRSimpleInteractable
            var simple = col.GetComponentInParent<XRSimpleInteractable>();
            if (simple != null && simple.enabled)
            {
                string btnLabel = GetButtonDisplayName(simple.gameObject.name);
                return "左键按下：" + btnLabel;
            }

            return null;
        }

        private void TriggerDesktopInteract(Collider col, float dist, XRGrabInteractable held)
        {
            if (col == null) return;
            LastActionBlockedByReach = false;
            LastBlockReason = "";

            // B4-03: context-sensitive 08-rail primary-click dock hand-over (no F key required).
            if (CanContextDockFrom08(col))
            {
                OrbitTraverse.Current.ApproachDock();
                return;
            }

            if (IsPhysicalAction(col))
            {
                var eye = mainCamera ? mainCamera.transform : transform;
                if (!PhysicalReach.CanReach(eye, col, PhysicalReach.DesktopReach))
                {
                    LastActionBlockedByReach = true;
                    LastBlockReason = "reach";
                    if(mainCamera && !Application.isBatchMode)
                    {
                        if(manual==null) manual=new FlightManual(mainCamera);
                        manual.TooFar();
                    }
                    return;
                }
            }

            // 1. 持件状态 → 插入插槽
            if (held != null)
            {
                var sock = ResolveSocketFromCollider(col);
                bool onSocket = sock != null && (col.transform == sock.transform || col.transform.IsChildOf(sock.transform));
                if (onSocket && dist <= PhysicalReach.DesktopReach + .05f)
                {
                    TryInsertHeldPropIntoSocket(sock);
                    return;
                }
                // 点在合闸/重启/机柜上时不偷偷插入，交给后续按钮守卫给提示。
            }

            // 2. EVA 扶手
            var handrail = col.GetComponentInParent<EVAHandrail>();
            if (handrail != null)
            {
                bool isOutside = airlockSequence != null && airlockSequence.IsOutside;
                switch (handrail.Role)
                {
                    case EVAHandrailRole.AirlockLadder:
                        if (!isOutside && airlockSequence != null && !airlockSequence.RequestLadder())
                            Debug.Log(airlockSequence.StatusBanner);
                        return;
                    case EVAHandrailRole.ExteriorHandrail:
                        if (isOutside && spaceLocomotion != null)
                        {
                            if(OrbitTraverse.Current) { OrbitTraverse.Current.Pull(handrail); return; }
                            Vector3 grabPos = handrail.AnchorTransform.position - Vector3.up * 0.95f;
                            spaceLocomotion.LeapToPosition(grabPos, () => audioAtmosphere?.PlayBoneConductionTap(null, 0.35f, 0.10f));
                            Debug.Log("已跃迁至 " + handrail.DisplayLabel);
                        }
                        return;
                    case EVAHandrailRole.RoboticArmMount:
                        if (isOutside && spaceLocomotion != null)
                        {
                            if (OrbitTraverse.Current)
                            {
                                OrbitTraverse.Current.Notify("请先在脚限位器面板对中锁止");
                                return;
                            }
                            Vector3 grabPos = handrail.AnchorTransform.position - Vector3.up * 0.95f;
                            spaceLocomotion.LeapToPosition(grabPos, () => audioAtmosphere?.PlayBoneConductionTap(null, 0.35f, 0.10f));
                            Debug.Log("已停靠机械臂脚限位器，需手动锁止");
                        }
                        return;
                    case EVAHandrailRole.AirlockReturn:
                        if (isOutside && airlockSequence != null)
                        {
                            airlockSequence.RequestNormalReturn();
                            Debug.Log("返舱请求已提交");
                        }
                        return;
                }
            }

            // 3. 舱内蓝色扶手平滑飘靠
            var interiorRail = col.GetComponentInParent<StationInteriorHandrail>();
            if (interiorRail != null && (airlockSequence == null || !airlockSequence.IsOutside))
            {
                microGravityPlayer?.GlideToHandrail(interiorRail);
                if(OrbitTraverse.Current) OrbitTraverse.Current.CabinGrip(interiorRail);
                Debug.Log("已抓稳 " + interiorRail.DisplayLabel + "（WASD 爬行 / Space 蹬壁弹射）");
                return;
            }

            // 3b. 舱内失重周边物件轻拨
            var ambientProp = col.GetComponentInParent<StationAmbientZeroGProp>();
            if (ambientProp != null)
            {
                Vector3 impulse = mainCamera != null
                    ? (mainCamera.transform.forward * 0.65f + Vector3.up * 0.12f)
                    : Vector3.forward * 0.65f;
                ambientProp.Nudge(impulse);
                audioAtmosphere?.PlayBoneConductionTap(null, 0.16f, 0.06f);
                return;
            }

            // 4. EVA 专属物体
            string matched = FindNamedAncestor(col.transform,
                "EVA_Suit_Equip_Trigger", "EVA_Suit_Display",
                "EVA_Helmet_Grab_Attach", "EVA_Helmet_Prop",
                "EVA_Btn_Depressurize", "EVA_Btn_Repressurize", "EVA_Btn_QuickEVA",
                "EVA_ExtInspect_Thermal", "Solar_Gimbal_Port", "EVA_Jetpack_Switch");

            switch (matched)
            {
                case "EVA_Suit_Equip_Trigger":
                case "EVA_Suit_Display":
                    suitController?.EquipSuit();
                    Debug.Log("已穿戴飞天舱外服（可再点击头盔或按 2 戴盔）");
                    return;
                case "EVA_Helmet_Grab_Attach":
                case "EVA_Helmet_Prop":
                    suitController?.EquipHelmet();
                    Debug.Log("已佩戴头盔并气密锁紧");
                    return;
                case "EVA_Btn_Depressurize":
                    if (airlockSequence != null && !airlockSequence.TryStartDepressurize())
                        Debug.Log(airlockSequence.StatusBanner);
                    else
                        Debug.Log("气闸泄压启动...");
                    return;
                case "EVA_Btn_Repressurize":
                    airlockSequence?.TryReturnAndRepressurize();
                    return;
                case "EVA_Btn_QuickEVA":
                    airlockSequence?.StartQuickEVADemo();
                    Debug.Log("一键快速穿盔泄压出舱中...");
                    return;
                case "EVA_Jetpack_Switch":
                    spaceLocomotion?.ToggleJetpack();
                    return;
            }

            // 5. 抓取维修零件
            if (held == null)
            {
                var grab = col.GetComponentInParent<XRGrabInteractable>();
                if (grab != null && grab.enabled && dist <= propGrabMaxDistance)
                {
                    TryDesktopGrabProp(grab);
                    return;
                }
            }

            // 6. 维修工位重启按钮（带清晰前置条件引导）
            var simple = col.GetComponentInParent<XRSimpleInteractable>();
            if (simple != null && simple.enabled)
            {
                var station = simple.GetComponentInParent<RepairStation>();
                if (station != null)
                {
                    var mission = StationMissionManager.Instance;
                    if (mission != null && !mission.IsMissionRunning && !mission.IsMissionComplete)
                    {
                        Debug.Log("请先点击全息屏【开始巡检】（或按 M 键立即启动任务），再按重启按钮");
                        return;
                    }
                    if (!station.HasRepairedThisRound && !station.IsModuleInserted)
                    {
                        Debug.Log("请先将对应维修零件插入 " + GetStationDisplayName(station) + " 插槽，再按重启按钮");
                        return;
                    }
                }

                simple.activated?.Invoke(new ActivateEventArgs());
                Debug.Log("已触发：" + GetButtonDisplayName(simple.gameObject.name));
            }
        }

        private static bool IsPhysicalAction(Collider col)
        {
            var handrail = col.GetComponentInParent<EVAHandrail>();
            if (handrail == null) return true;
            // 移动与安全返舱豁免：舱外扶手跃迁、气闸爬梯、天顶返舱、机械臂登乘。
            switch (handrail.Role)
            {
                case EVAHandrailRole.ExteriorHandrail:
                case EVAHandrailRole.AirlockLadder:
                case EVAHandrailRole.AirlockReturn:
                case EVAHandrailRole.RoboticArmMount:
                    return false;
                default:
                    return true;
            }
        }

        private static XRSocketInteractor ResolveSocketFromCollider(Collider col)
        {
            if (col == null) return null;
            var sock = col.GetComponentInParent<XRSocketInteractor>();
            if (sock != null) return sock;

            var station = col.GetComponentInParent<RepairStation>();
            if (station != null)
            {
                return station.GetComponentInChildren<XRSocketInteractor>(true);
            }
            return null;
        }

        private static RepairStation FindStationHolding(XRGrabInteractable grab)
        {
            if (grab == null) return null;
            var selectors = grab.interactorsSelecting;
            for (int i = 0; i < selectors.Count; i++)
            {
                if (selectors[i] is XRSocketInteractor sock)
                    return sock.GetComponentInParent<RepairStation>();
            }
            return null;
        }

        private static string GetPropDisplayName(string raw)
        {
            switch (raw)
            {
                case "Prop_BatteryCell": return "能源电池匣";
                case "Prop_O2Filter": return "环控氧滤芯";
                case "Prop_SpacePlantBox": return "太空水稻培养盒";
                default: return raw;
            }
        }

        private static string GetSocketDisplayName(string raw)
        {
            switch (raw)
            {
                case "Socket_Power": return "能源配电插槽";
                case "Socket_LifeSupport": return "环控生保插槽";
                case "Socket_BioLab": return "生物实验插槽";
                default: return raw;
            }
        }

        private static string GetStationDisplayName(RepairStation st)
        {
            if (st == null) return "维修工位";
            switch (st.StationId)
            {
                case "Power": return "能源配电柜";
                case "LifeSupport": return "环控生保柜";
                case "BioLab": return "微重力生物实验台";
                default: return st.StationId;
            }
        }

        private static string GetButtonDisplayName(string raw)
        {
            switch (raw)
            {
                case "Power_Restart_Button": return "能源系统重启按钮";
                case "LifeSupport_Restart_Button": return "环控生保重启按钮";
                case "BioLab_Launch_Button": return "微重力实验启动按钮";
                default: return raw;
            }
        }

        private void UpdateDesktopControllerPoses()
        {
            Transform camTf = mainCamera.transform;
            // Keep the lower edges of the exterior console labels clear of resting fingers.
            float restHeight = airlockSequence != null && airlockSequence.IsOutside ? -.282f : -.288f;
            // Keep the hands on the lower periphery. A slight breathing movement stays on the
            // glove meshes in preview. The tracked XR controller pose is never modified here.
            restHeight += .0036f * Mathf.Sin(Time.time * 1.23f);
            bool suitWorn = suitController != null && suitController.IsSuitWorn;
            if (leftControllerTransform != null)
            {
                bool inspectWrist = raisingWristHud && suitController != null && suitController.IsHelmetOn;
                Vector3 localPos = inspectWrist
                    ? new Vector3(-0.14f, -0.13f, 0.36f)
                    : (suitWorn ? new Vector3(-.245f,restHeight,.445f) : new Vector3(-.326f,restHeight,.427f));
                Quaternion localRot = inspectWrist
                    ? Quaternion.Euler(28f, 180f, 0f)
                    : Quaternion.Euler(14f, 188f, 0f);

                leftControllerTransform.position = camTf.TransformPoint(localPos);
                leftControllerTransform.rotation = camTf.rotation * localRot;
            }

            if (rightControllerTransform != null)
            {
                Vector3 rightLocal = suitWorn ? new Vector3(.245f,restHeight,.445f) : HeldProp ? new Vector3(.308f,-.245f,.472f) : new Vector3(.326f,restHeight-.006f,.427f);
                rightControllerTransform.position = camTf.TransformPoint(rightLocal);
                rightControllerTransform.rotation = camTf.rotation * Quaternion.Euler(14f, 172f, 0f);
            }
        }

        private static string FindNamedAncestor(Transform t, params string[] names)
        {
            while (t != null)
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (string.Equals(t.name, names[i], StringComparison.Ordinal))
                        return names[i];
                }
                t = t.parent;
            }
            return null;
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
            {
                if (tr != null && string.Equals(tr.name, targetName, StringComparison.Ordinal))
                    return tr;
            }
            return null;
        }
    }
}
