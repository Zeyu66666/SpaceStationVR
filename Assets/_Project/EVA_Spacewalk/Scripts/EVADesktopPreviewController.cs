using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// PC 桌面无头显试玩控制器（仅在未检测到运行中的 XR Display Subsystem 时自动激活）：
    /// - 接管真机 Pico Neo 3 或已连接 PCVR 头显时会自动禁用，零冲突、不修改任何预制体资产；
    /// - 支持右键按住拖动转向 / Tab 锁定鼠标自由视角 / 方向键转向；
    /// - 支持 WASD 舱内四舱漫游与舱外微重力漂移（开启喷气背包后自动交还 EVASpaceLocomotion 控制）；
    /// - 支持左键直接点击 3D 交互件（宇航服、头盔、泄压/一键出舱按钮、爬梯、12 根金色扶手、机械臂、隔热盖板等）；
    /// - 提供 1/2/3/4/F/G/J/R/B/T/V/H 快捷键与简洁可隐藏的中文提示条。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVADesktopPreviewController : MonoBehaviour
    {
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
        [SerializeField] private float indoorMoveSpeed = 2.4f;
        [SerializeField] private float exteriorDriftSpeed = 1.4f;
        [SerializeField] private float sprintMultiplier = 1.65f;
        [SerializeField] private float interactMaxDistance = 26f;
        [SerializeField] private float desktopEyeHeight = 1.36144f;

        private bool isDesktopActive;
        private bool cursorLocked;
        private bool showHelpOverlay = true;
        private bool raisingWristHud;
        private float yaw;
        private float pitch;

        private TrackedPoseDriver cachedPoseDriver;
        private ActionBasedController cachedLeftCtrl;
        private ActionBasedController cachedRightCtrl;

        private string hoverPrompt;
        private Collider hoveredCollider;
        private string toastMessage;
        private float toastExpireTime;

        private Font guiFont;
        private GUIStyle boxStyle;
        private GUIStyle titleStyle;
        private GUIStyle bodyStyle;
        private GUIStyle promptStyle;
        private GUIStyle toastStyle;
        private GUIStyle crosshairStyle;
        private Texture2D darkBgTex;
        private Texture2D accentBgTex;

        public bool IsDesktopPreviewActive => isDesktopActive;
        public bool IsCursorLocked => cursorLocked;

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

            // 检测到真机/串流 XR 显示子系统正在运行时，自动退让以免干扰真实 VR 体验
            if (IsActiveXRDisplayRunning())
            {
                isDesktopActive = false;
                enabled = false;
                return;
            }

            isDesktopActive = true;

            if (mainCamera != null)
            {
                cachedPoseDriver = mainCamera.GetComponent<TrackedPoseDriver>();
                if (cachedPoseDriver != null) cachedPoseDriver.enabled = false;
                mainCamera.transform.localPosition = Vector3.zero;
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

        private void OnDestroy()
        {
            if (airlockSequence != null)
            {
                airlockSequence.AirlockStateChanged -= OnAirlockStateChanged;
            }
            SetCursorLocked(false);
            if (darkBgTex != null) Destroy(darkBgTex);
            if (accentBgTex != null) Destroy(accentBgTex);
        }

        private void OnDisable()
        {
            SetCursorLocked(false);
        }

        private void OnAirlockStateChanged(EVAAirlockState state)
        {
            if (state == EVAAirlockState.OutsideEVA || state == EVAAirlockState.PressurizedIndoors)
            {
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

            // 再次检查：若运行中途启动了真实 XR Display，则自动交出控制权
            if (IsActiveXRDisplayRunning())
            {
                if (cachedPoseDriver != null) cachedPoseDriver.enabled = true;
                if (cachedLeftCtrl != null) cachedLeftCtrl.enableInputTracking = true;
                if (cachedRightCtrl != null) cachedRightCtrl.enableInputTracking = true;
                SetCursorLocked(false);
                isDesktopActive = false;
                enabled = false;
                return;
            }

            if (Application.isBatchMode) return;

            HandleCursorLockKeys();
            HandleLookInput();
            HandleMoveInput();
            HandleHotkeys();
            UpdateHoverAndClick();
        }

        private void LateUpdate()
        {
            if (!isDesktopActive || mainCamera == null || Application.isBatchMode) return;
            UpdateDesktopControllerPoses();
        }

        private void HandleCursorLockKeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.tabKey.wasPressedThisFrame)
            {
                SetCursorLocked(!cursorLocked);
                ShowToast(cursorLocked ? "已进入自由视角（晃动鼠标转头，Tab/Esc 退出）" : "已恢复鼠标指针模式（按住右键拖动转头）");
            }
            else if (cursorLocked && kb.escapeKey.wasPressedThisFrame)
            {
                SetCursorLocked(false);
            }

            if (kb.hKey.wasPressedThisFrame)
            {
                showHelpOverlay = !showHelpOverlay;
            }

            if (kb.vKey.wasPressedThisFrame && suitController != null && suitController.IsHelmetOn)
            {
                raisingWristHud = !raisingWristHud;
                ShowToast(raisingWristHud ? "已抬起左手腕清单面板（可直接左键点击按钮）" : "已放下左手腕清单面板");
            }
        }

        private void SetCursorLocked(bool locked)
        {
            cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleLookInput()
        {
            float deltaYaw = 0f;
            float deltaPitch = 0f;

            var mouse = Mouse.current;
            if (mouse != null && (cursorLocked || mouse.rightButton.isPressed))
            {
                Vector2 delta = mouse.delta.ReadValue();
                deltaYaw += delta.x * mouseSensitivity;
                deltaPitch -= delta.y * mouseSensitivity;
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
                yaw = (yaw + deltaYaw) % 360f;
                pitch = Mathf.Clamp(pitch + deltaPitch, -80f, 80f);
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
            // 机械臂巡游或冷气喷气背包开启时，不重复叠加位移（交由对应物理脚本接管）
            if (isOutside && roboticArmRide != null && roboticArmRide.IsRiding) return;
            if (isOutside && spaceLocomotion != null && spaceLocomotion.IsJetpackEnabled) return;

            float forward = 0f;
            float strafe = 0f;
            float vertical = 0f;
            if (kb.wKey.isPressed) forward += 1f;
            if (kb.sKey.isPressed) forward -= 1f;
            if (kb.dKey.isPressed) strafe += 1f;
            if (kb.aKey.isPressed) strafe -= 1f;
            if (isOutside)
            {
                if (kb.eKey.isPressed || kb.spaceKey.isPressed) vertical += 1f;
                if (kb.qKey.isPressed || kb.leftCtrlKey.isPressed) vertical -= 1f;
            }

            if (Mathf.Abs(forward) < 1e-3f && Mathf.Abs(strafe) < 1e-3f && Mathf.Abs(vertical) < 1e-3f)
            {
                return;
            }

            float speed = isOutside ? exteriorDriftSpeed : indoorMoveSpeed;
            if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
            {
                speed *= sprintMultiplier;
            }

            Transform basis = mainCamera.transform;
            Vector3 moveDir;
            if (isOutside)
            {
                Vector3 fwd = basis.forward;
                Vector3 right = basis.right;
                moveDir = fwd * forward + right * strafe + Vector3.up * vertical;
            }
            else
            {
                Vector3 fwd = basis.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-4f) fwd = playerRig.forward;
                fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                moveDir = fwd * forward + right * strafe;
            }

            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();
            Vector3 nextPos = playerRig.position + moveDir * (speed * Time.deltaTime);

            // 舱内沿四舱通道柔和限位，防止无碰撞舱壁穿出太空
            if (!isOutside)
            {
                nextPos.x = Mathf.Clamp(nextPos.x, -1.35f, 1.35f);
                nextPos.y = -1.55f;
                nextPos.z = Mathf.Clamp(nextPos.z, -7.80f, 9.85f);
            }

            playerRig.position = nextPos;
        }

        private void HandleHotkeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame && suitController != null)
            {
                suitController.EquipSuit();
                ShowToast("已穿戴飞天舱外服躯干（按 2 佩戴头盔）");
            }
            else if (kb.digit2Key.wasPressedThisFrame && suitController != null)
            {
                suitController.EquipHelmet();
                ShowToast("已佩戴头盔并气密锁紧（按 3 开始泄压，G 开合镀金镜）");
            }
            else if (kb.digit3Key.wasPressedThisFrame && airlockSequence != null)
            {
                if (airlockSequence.TryStartDepressurize())
                {
                    ShowToast("节点气闸开始泄压（3.5 秒后按 4 或点击爬梯出舱）");
                }
                else
                {
                    ShowToast(airlockSequence.StatusBanner);
                }
            }
            else if (kb.digit4Key.wasPressedThisFrame && airlockSequence != null)
            {
                if (airlockSequence.TryExitToExterior())
                {
                    ShowToast("正在穿越天顶气闸进入太空舱外...");
                }
                else
                {
                    ShowToast(airlockSequence.StatusBanner);
                }
            }
            else if (kb.fKey.wasPressedThisFrame && airlockSequence != null)
            {
                airlockSequence.StartQuickEVADemo();
                ShowToast("一键快速穿盔泄压出舱中...");
            }
            else if (kb.rKey.wasPressedThisFrame && roboticArmRide != null)
            {
                if (airlockSequence == null || !airlockSequence.IsOutside)
                {
                    ShowToast("请先出舱后再乘坐天和机械臂外景巡游");
                }
                else if (roboticArmRide.IsRiding)
                {
                    roboticArmRide.StopTour(resetArmPose: false);
                    ShowToast("已脱离天和机械臂巡游");
                }
                else
                {
                    inspectController?.CompleteCheckpoint(0);
                    roboticArmRide.StartTour(playerRig);
                    ShowToast("天和机械臂外景巡游已启动（按 R 可随时脱离）");
                }
            }
            else if (kb.bKey.wasPressedThisFrame && safetyTether != null)
            {
                if (airlockSequence != null && airlockSequence.IsOutside)
                {
                    safetyTether.ReelBackToAirlock();
                    ShowToast("安全系绳收绳中，正在平缓返回天顶气闸口...");
                }
                else
                {
                    ShowToast("当前位于舱内，无需收绳");
                }
            }
            else if (kb.tKey.wasPressedThisFrame && airlockSequence != null)
            {
                if (airlockSequence.IsOutside)
                {
                    airlockSequence.TryReturnAndRepressurize();
                    ShowToast("正在返舱并重新充压至 101.3 kPa...");
                }
                else if (suitController != null && suitController.IsSuitWorn)
                {
                    suitController.UnequipAll();
                    raisingWristHud = false;
                    ShowToast("已脱下宇航服，恢复舱内常服状态");
                }
            }
        }

        private void UpdateHoverAndClick()
        {
            hoverPrompt = null;
            hoveredCollider = null;

            var mouse = Mouse.current;
            if (mouse == null) return;

            bool pointerOverUi = !cursorLocked && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (pointerOverUi) return;

            Ray ray = cursorLocked
                ? mainCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : mainCamera.ScreenPointToRay(mouse.position.ReadValue());

            if (Physics.Raycast(ray, out RaycastHit hit, interactMaxDistance, ~0, QueryTriggerInteraction.Collide))
            {
                hoveredCollider = hit.collider;
                hoverPrompt = DescribeInteractable(hoveredCollider);

                if (mouse.leftButton.wasPressedThisFrame && !string.IsNullOrEmpty(hoverPrompt))
                {
                    TriggerDesktopInteract(hoveredCollider);
                }
            }
        }

        private string DescribeInteractable(Collider col)
        {
            if (col == null) return null;

            var handrail = col.GetComponentInParent<EVAHandrail>();
            if (handrail != null)
            {
                bool isOutside = airlockSequence != null && airlockSequence.IsOutside;
                switch (handrail.Role)
                {
                    case EVAHandrailRole.AirlockLadder:
                        return isOutside ? null : "左键点击：攀爬天顶爬梯出舱";
                    case EVAHandrailRole.ExteriorHandrail:
                        return isOutside ? ("左键点击：平滑跃迁至 " + handrail.DisplayLabel) : null;
                    case EVAHandrailRole.RoboticArmMount:
                        return isOutside ? "左键点击：登上天和机械臂外景巡游" : null;
                    case EVAHandrailRole.AirlockReturn:
                        return isOutside ? "左键点击：从天顶气闸口返舱复压" : null;
                }
            }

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
                    return "左键点击：10 秒一键快速穿盔出舱";
                case "EVA_ExtInspect_Thermal":
                    return (airlockSequence != null && airlockSequence.IsOutside) ? "左键点击：打开并检查穹顶隔热盖板" : null;
                case "Solar_Gimbal_Port":
                    return (airlockSequence != null && airlockSequence.IsOutside) ? "左键点击：核查太阳翼供电根部" : null;
                case "EVA_Jetpack_Switch":
                    return (airlockSequence != null && airlockSequence.IsOutside) ? "左键点击：开关 MMU 冷气喷气背包" : null;
            }

            var simple = col.GetComponentInParent<XRSimpleInteractable>();
            if (simple != null && simple.enabled)
            {
                return "左键点击：交互 " + simple.gameObject.name;
            }

            return null;
        }

        private void TriggerDesktopInteract(Collider col)
        {
            if (col == null) return;

            var handrail = col.GetComponentInParent<EVAHandrail>();
            if (handrail != null)
            {
                bool isOutside = airlockSequence != null && airlockSequence.IsOutside;
                switch (handrail.Role)
                {
                    case EVAHandrailRole.AirlockLadder:
                        if (!isOutside && airlockSequence != null)
                        {
                            if (!airlockSequence.TryExitToExterior()) ShowToast(airlockSequence.StatusBanner);
                        }
                        return;
                    case EVAHandrailRole.ExteriorHandrail:
                        if (isOutside && spaceLocomotion != null)
                        {
                            Vector3 grabPos = handrail.AnchorTransform.position - Vector3.up * 0.95f;
                            spaceLocomotion.LeapToPosition(grabPos, () => audioAtmosphere?.PlayBoneConductionTap(null, 0.35f, 0.10f));
                            ShowToast("已跃迁至 " + handrail.DisplayLabel);
                        }
                        return;
                    case EVAHandrailRole.RoboticArmMount:
                        if (isOutside && roboticArmRide != null)
                        {
                            inspectController?.CompleteCheckpoint(0);
                            roboticArmRide.StartTour(playerRig);
                            ShowToast("已登上天和机械臂外景巡游（按 R 可脱离）");
                        }
                        return;
                    case EVAHandrailRole.AirlockReturn:
                        if (isOutside && airlockSequence != null)
                        {
                            airlockSequence.TryReturnAndRepressurize();
                            ShowToast("正在从天顶气闸返舱复压...");
                        }
                        return;
                }
            }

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
                    ShowToast("已穿戴飞天舱外服（可再点击头盔或按 2 戴盔）");
                    return;
                case "EVA_Helmet_Grab_Attach":
                case "EVA_Helmet_Prop":
                    suitController?.EquipHelmet();
                    ShowToast("已佩戴头盔并气密锁紧");
                    return;
                case "EVA_Btn_Depressurize":
                    if (airlockSequence != null && !airlockSequence.TryStartDepressurize())
                        ShowToast(airlockSequence.StatusBanner);
                    else
                        ShowToast("气闸泄压启动...");
                    return;
                case "EVA_Btn_Repressurize":
                    airlockSequence?.TryReturnAndRepressurize();
                    return;
                case "EVA_Btn_QuickEVA":
                    airlockSequence?.StartQuickEVADemo();
                    ShowToast("一键快速穿盔泄压出舱中...");
                    return;
                case "EVA_ExtInspect_Thermal":
                    inspectController?.CompleteCheckpoint(2);
                    ShowToast("已完成打卡：穹顶隔热盖板已翻转核验");
                    return;
                case "Solar_Gimbal_Port":
                    inspectController?.CompleteCheckpoint(1);
                    ShowToast("已完成打卡：太阳翼供电根部核验正常");
                    return;
                case "EVA_Jetpack_Switch":
                    spaceLocomotion?.ToggleJetpack();
                    return;
            }

            // 兼容主场景中其他 XRSimpleInteractable（例如三处工位重启按钮）
            var simple = col.GetComponentInParent<XRSimpleInteractable>();
            if (simple != null && simple.enabled)
            {
                simple.activated?.Invoke(new ActivateEventArgs());
                ShowToast("已触发：" + simple.gameObject.name);
            }
        }

        private void UpdateDesktopControllerPoses()
        {
            Transform camTf = mainCamera.transform;
            bool suitWorn = suitController != null && suitController.IsSuitWorn;
            if (leftControllerTransform != null)
            {
                bool inspectWrist = raisingWristHud && suitController != null && suitController.IsHelmetOn;
                Vector3 localPos = inspectWrist
                    ? new Vector3(-0.14f, -0.13f, 0.36f)
                    : (suitWorn ? new Vector3(-0.26f, -0.26f, 0.44f) : new Vector3(-0.28f, -0.34f, 0.42f));
                Quaternion localRot = inspectWrist
                    ? Quaternion.Euler(28f, 180f, 0f)
                    : Quaternion.Euler(14f, 188f, 0f);

                leftControllerTransform.position = camTf.TransformPoint(localPos);
                leftControllerTransform.rotation = camTf.rotation * localRot;
            }

            if (rightControllerTransform != null)
            {
                Vector3 rightLocal = suitWorn ? new Vector3(0.26f, -0.26f, 0.44f) : new Vector3(0.28f, -0.34f, 0.42f);
                rightControllerTransform.position = camTf.TransformPoint(rightLocal);
                rightControllerTransform.rotation = camTf.rotation * Quaternion.Euler(14f, 172f, 0f);
            }
        }

        private void ShowToast(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            toastMessage = msg;
            toastExpireTime = Time.unscaledTime + 3.2f;
        }

        private void EnsureGuiStyles()
        {
            if (boxStyle != null) return;

            guiFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 14);

            darkBgTex = MakeSolidTex(new Color(0.02f, 0.07f, 0.14f, 0.76f));
            accentBgTex = MakeSolidTex(new Color(0.06f, 0.24f, 0.38f, 0.86f));

            boxStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = darkBgTex },
                padding = new RectOffset(12, 12, 8, 8)
            };

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                font = guiFont,
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.45f, 0.92f, 1f, 1f) }
            };

            bodyStyle = new GUIStyle(GUI.skin.label)
            {
                font = guiFont,
                fontSize = 13,
                wordWrap = true,
                normal = { textColor = new Color(0.92f, 0.96f, 1f, 1f) }
            };

            promptStyle = new GUIStyle(GUI.skin.box)
            {
                font = guiFont,
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = accentBgTex, textColor = Color.white },
                padding = new RectOffset(14, 14, 6, 6)
            };

            toastStyle = new GUIStyle(GUI.skin.box)
            {
                font = guiFont,
                fontSize = 14,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = darkBgTex, textColor = new Color(1f, 0.92f, 0.55f, 1f) },
                padding = new RectOffset(14, 14, 6, 6)
            };

            crosshairStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.55f, 0.95f, 1f, 0.85f) }
            };
        }

        private static Texture2D MakeSolidTex(Color c)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, c);
            tex.Apply();
            return tex;
        }

        private void OnGUI()
        {
            if (!isDesktopActive || Application.isBatchMode) return;
            EnsureGuiStyles();

            // 自由视角准星
            if (cursorLocked)
            {
                GUI.Label(new Rect(Screen.width * 0.5f - 12f, Screen.height * 0.5f - 12f, 24f, 24f), "+", crosshairStyle);
            }

            // 悬停交互提示
            if (!string.IsNullOrEmpty(hoverPrompt))
            {
                float w = Mathf.Min(460f, Screen.width - 40f);
                GUI.Box(new Rect((Screen.width - w) * 0.5f, Screen.height - 92f, w, 36f), hoverPrompt, promptStyle);
            }

            // 顶部短暂状态提示
            if (!string.IsNullOrEmpty(toastMessage) && Time.unscaledTime < toastExpireTime)
            {
                float w = Mathf.Min(520f, Screen.width - 40f);
                GUI.Box(new Rect((Screen.width - w) * 0.5f, 16f, w, 34f), toastMessage, toastStyle);
            }

            // 左上角键鼠试玩提示条（按 H 可一键隐藏）
            if (!showHelpOverlay) return;

            bool isOutside = airlockSequence != null && airlockSequence.IsOutside;
            string phaseText = isOutside
                ? (spaceLocomotion != null && spaceLocomotion.IsJetpackEnabled ? "当前：舱外 · 喷气背包模式" : "当前：舱外 · 扶手漫步模式")
                : (suitController != null && suitController.IsHelmetOn ? "当前：舱内 · 已戴头盔" :
                   suitController != null && suitController.IsSuitWorn ? "当前：舱内 · 已穿宇航服" : "当前：舱内 · 常服状态");

            float panelW = 365f;
            float panelH = 148f;
            GUILayout.BeginArea(new Rect(14f, 14f, panelW, panelH), boxStyle);
            GUILayout.Label("PC 无头显试玩模式  |  " + phaseText, titleStyle);
            GUILayout.Label(
                "视角：按住鼠标右键拖动转头（Tab 切换自由鼠标视角）\n" +
                "移动：WASD 移动" + (isOutside ? " · Q/E 上下浮动" : "") + " · Shift 加速\n" +
                "交互：鼠标左键直接点宇航服/头盔/按钮/扶手/机械臂\n" +
                "流程：1穿服 · 2戴盔 · 3泄压 · 4出舱 · F一键直达舱外\n" +
                "舱外：G镀金镜 · J喷气背包 · R机械臂 · B收绳 · T返舱 · V看腕表 · H隐藏",
                bodyStyle);
            GUILayout.EndArea();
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
