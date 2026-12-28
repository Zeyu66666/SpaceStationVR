using System;
using System.Collections;
using SpaceStationVR.Interaction;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA
{
    public enum EVASuitState
    {
        Unworn = 0,
        SuitWorn = 1,
        HelmetOn = 2
    }

    /// <summary>
    /// 飞天舱外航天服穿戴状态机（Unworn → SuitWorn → HelmetOn）：
    /// - 穿躯干：压暗 0.35s + 锁扣音效，隐藏展示架躯干，左右手切为加厚增压手套并显示胸前电控台；
    /// - 戴头盔：抓取头盔贴近头部 <=0.35m 或直接触发穿戴，激活面窗内框（>85% 视野）、HUD 与头盔呼吸声；
    /// - 滤光镜：平滑旋转 EVA_GoldVisor_Pivot（0° ↔ 55°）模拟防眩镀金遮阳罩。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVASuitController : MonoBehaviour
    {
        [Header("气闸展示架道具（SpaceStation_Interior）")]
        [SerializeField] private GameObject suitDisplayRoot;
        [SerializeField] private XRBaseInteractable suitEquipInteractable;
        [SerializeField] private GameObject helmetPropRoot;
        [SerializeField] private XRGrabInteractable helmetPropGrab;

        [Header("第一人称穿戴套件（EVA_FirstPersonRig）")]
        [SerializeField] private GameObject gloveLeft;
        [SerializeField] private GameObject gloveRight;
        [SerializeField] private GameObject visorFrameFP;
        [SerializeField] private Transform goldVisorPivot;
        [SerializeField] private GameObject goldVisorFP;
        [SerializeField] private Transform chestDcmFP;
        [SerializeField] private XRBaseInteractable jetpackSwitchInteractable;
        [SerializeField] private Transform tetherPlayerAttach;

        [Header("玩家底座与协作组件")]
        [SerializeField] private Transform mainCamera;
        [SerializeField] private ActionBasedController leftController;
        [SerializeField] private ActionBasedController rightController;
        [SerializeField] private EVAScreenFader screenFader;
        [SerializeField] private EVAAudioAtmosphere audioAtmosphere;

        [Header("穿戴与滤光镜参数")]
        [SerializeField] private float helmetSnapDistance = 0.38f;
        [SerializeField] private float equipFadeHalfDuration = 0.175f;
        [SerializeField] private Vector3 goldVisorDownLocalEulerOffset = new Vector3(55f, 0f, 0f);
        [SerializeField] private float goldVisorSpeed = 180f;
        [SerializeField] private Vector3 chestLocalOffsetFromHead = new Vector3(0f, -0.46f, 0.16f);
        private const float ChestDropMeters = 0.58f;
        private const float ChestForwardMeters = 0.07f;
        private const float ChestScale = 0.72f;
        private const float ChestLookDownDot = 0.38f;

        private EVASuitState currentState = EVASuitState.Unworn;
        private bool goldVisorDown;
        private float goldVisorBlend;
        private Quaternion goldVisorUpRot = Quaternion.identity;
        private bool goldVisorRotCaptured;

        private Vector3 helmetSpawnPos;
        private Quaternion helmetSpawnRot;
        private Transform helmetSpawnParent;
        private bool helmetSpawnCaptured;
        private bool isEquippingSuit;
        private bool jetpackSwitchAllowed;
        private float jetpackSwitchUnlockAt;

        public EVASuitState CurrentState => currentState;
        public bool IsSuitWorn => currentState >= EVASuitState.SuitWorn;
        public bool IsHelmetOn => currentState == EVASuitState.HelmetOn;
        public bool IsGoldVisorDown => goldVisorDown;
        public float GoldVisorBlend => goldVisorBlend;
        public Transform TetherPlayerAttach => tetherPlayerAttach;
        public Transform ConsoleMount => chestDcmFP;
        public bool UsesSuitHarness { get; private set; }

        // The full-body outfit supplies a permanent socket. Keep the same XRI switch,
        // telemetry display and tether transform as the original equipment.
        public void SetHarnessBound(bool bound)
        {
            UsesSuitHarness = bound;
            if (chestDcmFP != null)
                chestDcmFP.gameObject.SetActive(IsSuitWorn && (bound || mainCamera != null &&
                    Vector3.Dot(mainCamera.forward, Vector3.down) >= ChestLookDownDot));
            ApplyJetpackSwitchState();
        }

        public void SetJetpackSwitchInteractable(bool allowed)
        {
            if (allowed && !jetpackSwitchAllowed)
                jetpackSwitchUnlockAt = Time.unscaledTime + 1.2f;
            jetpackSwitchAllowed = allowed;
            ApplyJetpackSwitchState();
        }

        private void ApplyJetpackSwitchState()
        {
            if (jetpackSwitchInteractable == null) return;
            // On VR headsets (PICO Neo 3), tracked hands naturally rest at chest height
            // inside this collider, causing XRDirectInteractor Grip/Trigger presses to
            // repeatedly toggle jetpack by accident. VR toggles jetpack solely via the
            // left-wrist menu button (Btn_EVA_Jetpack).
            bool vrHeadset = Application.platform == RuntimePlatform.Android || UnityEngine.XR.XRSettings.isDeviceActive;
            bool active = !vrHeadset && IsSuitWorn && jetpackSwitchAllowed;
            jetpackSwitchInteractable.enabled = active;
            foreach (var col in jetpackSwitchInteractable.GetComponentsInChildren<Collider>(true))
                if (col != null) col.enabled = active;
        }

        public event Action<EVASuitState> SuitStateChanged;
        public event Action<bool> GoldVisorToggled;
        public event Action JetpackSwitchActivated;

        public void BindSceneRefs(
            GameObject suitDisplay,
            XRBaseInteractable suitTrigger,
            GameObject helmetProp,
            XRGrabInteractable helmetGrab,
            GameObject fpGloveL,
            GameObject fpGloveR,
            GameObject fpVisorFrame,
            Transform fpGoldPivot,
            GameObject fpGoldVisor,
            Transform fpChestDcm,
            XRBaseInteractable chestJetpackSwitch,
            Transform fpTetherAttach,
            Transform cam,
            ActionBasedController leftCtrl,
            ActionBasedController rightCtrl,
            EVAScreenFader fader,
            EVAAudioAtmosphere audio)
        {
            suitDisplayRoot = suitDisplay;
            suitEquipInteractable = suitTrigger;
            helmetPropRoot = helmetProp;
            helmetPropGrab = helmetGrab;
            gloveLeft = fpGloveL;
            gloveRight = fpGloveR;
            visorFrameFP = fpVisorFrame;
            goldVisorPivot = fpGoldPivot;
            goldVisorFP = fpGoldVisor;
            chestDcmFP = fpChestDcm;
            jetpackSwitchInteractable = chestJetpackSwitch;
            tetherPlayerAttach = fpTetherAttach;
            mainCamera = cam;
            leftController = leftCtrl;
            rightController = rightCtrl;
            screenFader = fader;
            audioAtmosphere = audio;
        }

        private void Awake()
        {
            if (mainCamera == null && Camera.main != null) mainCamera = Camera.main.transform;
            if (chestDcmFP != null)
            {
                chestDcmFP.localScale = Vector3.one * ChestScale;
            }

            if (goldVisorPivot != null && !goldVisorRotCaptured)
            {
                goldVisorUpRot = goldVisorPivot.localRotation;
                goldVisorRotCaptured = true;
            }

            if (helmetPropRoot != null && !helmetSpawnCaptured)
            {
                helmetSpawnParent = helmetPropRoot.transform.parent;
                helmetSpawnPos = helmetPropRoot.transform.localPosition;
                helmetSpawnRot = helmetPropRoot.transform.localRotation;
                helmetSpawnCaptured = true;
            }

            ApplyVisualStateImmediate();
        }

        private void OnEnable()
        {
            if (suitEquipInteractable != null)
            {
                suitEquipInteractable.activated.AddListener(OnSuitEquipInteract);
                suitEquipInteractable.selectEntered.AddListener(OnSuitEquipSelect);
            }

            if (helmetPropGrab != null)
            {
                helmetPropGrab.activated.AddListener(OnHelmetActivated);
            }

            if (jetpackSwitchInteractable != null)
            {
                jetpackSwitchInteractable.activated.AddListener(OnJetpackSwitchPressed);
                jetpackSwitchInteractable.selectEntered.AddListener(OnJetpackSwitchSelected);
            }
        }

        private void OnDisable()
        {
            if (suitEquipInteractable != null)
            {
                suitEquipInteractable.activated.RemoveListener(OnSuitEquipInteract);
                suitEquipInteractable.selectEntered.RemoveListener(OnSuitEquipSelect);
            }

            if (helmetPropGrab != null)
            {
                helmetPropGrab.activated.RemoveListener(OnHelmetActivated);
            }

            if (jetpackSwitchInteractable != null)
            {
                jetpackSwitchInteractable.activated.RemoveListener(OnJetpackSwitchPressed);
                jetpackSwitchInteractable.selectEntered.RemoveListener(OnJetpackSwitchSelected);
            }
        }

        private void Update()
        {
            // 1. 抓起头盔靠近头部 <= 0.38m 自动吸附佩戴
            if (!IsHelmetOn && helmetPropGrab != null && helmetPropGrab.isSelected && mainCamera != null)
            {
                float dist = Vector3.Distance(helmetPropGrab.transform.position, mainCamera.position);
                if (dist <= helmetSnapDistance)
                {
                    EquipHelmet();
                }
            }

            // 2. 胸前电控台跟随头显水平朝向（低头即可自然查看胸前开关与系绳扣）
            if (!UsesSuitHarness && IsSuitWorn && chestDcmFP != null && mainCamera != null)
            {
                Vector3 fwd = mainCamera.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                Quaternion yawRot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                chestDcmFP.position = mainCamera.position + yawRot * new Vector3(0f, -ChestDropMeters, ChestForwardMeters);
                chestDcmFP.rotation = yawRot;
                // 只在真正低头查看时出现；平视/抬头时不进入视野，避免挡住前方。
                bool showChest = Vector3.Dot(mainCamera.forward, Vector3.down) >= ChestLookDownDot;
                if (chestDcmFP.gameObject.activeSelf != showChest) chestDcmFP.gameObject.SetActive(showChest);
            }

            // 3. 金色防眩滤光镜平滑翻转（0° ↔ 55°）
            if (goldVisorPivot != null && goldVisorRotCaptured)
            {
                float target = goldVisorDown ? 1f : 0f;
                if (Mathf.Abs(goldVisorBlend - target) > 0.001f)
                {
                    float step = (goldVisorSpeed / 55f) * Time.deltaTime;
                    goldVisorBlend = Mathf.MoveTowards(goldVisorBlend, target, step);
                    ApplyGoldVisorRotation();
                }
            }

            // 4. 桌面调试快捷键（G 键切换镀金滤光镜）
            if (!SpaceStationVR.Dawn.OrbitMenu.Blocked && IsHelmetOn && Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
            {
                ToggleGoldVisor();
            }
        }

        private void LateUpdate()
        {
            // XRI ActionBasedController 的默认手柄模型可能在 Start 时实例化，保持穿戴态隐藏
            if (IsSuitWorn)
            {
                SetDefaultControllerModelsVisible(false);
            }
        }

        private void OnSuitEquipInteract(ActivateEventArgs _) => EquipSuit();
        private void OnSuitEquipSelect(SelectEnterEventArgs _) => EquipSuit();
        private void OnHelmetActivated(ActivateEventArgs e)
        {
            if (Dawn.OrbitMenu.Blocked) return;
            // XRI hover activation does not run the grabbing select filter.
            // Apply the same reach requirement without demanding another hand.
            if (e.interactorObject != null && helmetPropGrab)
            {
                var hand=e.interactorObject.transform;
                var target=helmetPropGrab.GetComponentInChildren<Collider>();
                bool canReach=e.interactorObject is XRRayInteractor
                    ? PhysicalReach.RayCanReach(hand,target) && !PhysicalReach.BlockedByWall(hand,target)
                    : PhysicalReach.HandCanReach(hand,target);
                if (!canReach) return;
            }
            EquipHelmet();
        }

        // Leave XRI's registered collider and Rigidbody intact. The old mesh
        // box extends well past the replacement helmet: a near hand can start
        // inside invisible air and a raycast then cannot hit the helmet at all.
        internal void FitHelmetHitVolume(GameObject visible)
        {
            if (!visible || !helmetPropGrab || !helmetPropGrab.TryGetComponent<BoxCollider>(out var box)) return;
            var worldToBox=box.transform.worldToLocalMatrix;
            bool found=false;
            Bounds fitted=default;
            foreach(var mesh in visible.GetComponentsInChildren<MeshFilter>())
            {
                if(!mesh.sharedMesh || !mesh.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled) continue;
                var toBox=worldToBox*mesh.transform.localToWorldMatrix;
                var b=mesh.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    var p=b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    p=toBox.MultiplyPoint3x4(p);
                    if(!found){fitted=new Bounds(p,Vector3.zero);found=true;}
                    else fitted.Encapsulate(p);
                }
            }
            if(!found) return;
            var scale=box.transform.lossyScale;
            fitted.Expand(new Vector3(.018f/Mathf.Max(.001f,Mathf.Abs(scale.x)),
                .018f/Mathf.Max(.001f,Mathf.Abs(scale.y)),.018f/Mathf.Max(.001f,Mathf.Abs(scale.z))));
            box.center=fitted.center;
            box.size=fitted.size;
        }
        float lastJetpackPress = -1f;
        internal bool IsJetpackSwitch(Collider col) => jetpackSwitchInteractable && col &&
            col.transform.IsChildOf(jetpackSwitchInteractable.transform);

        void PressJetpack(IXRInteractor interactor, bool fromSelect)
        {
            // XRI can send both select and activate during one squeeze.
            // Also block accidental chest-switch triggers right after EVA exit or stray ray sweeps.
            if (SpaceStationVR.Dawn.OrbitMenu.Blocked || Time.unscaledTime < jetpackSwitchUnlockAt ||
                Time.unscaledTime - lastJetpackPress < .30f) return;
            if (interactor is XRRayInteractor)
            {
                if (fromSelect) return;
                if (mainCamera != null && Vector3.Dot(mainCamera.forward, Vector3.down) < 0.30f) return;
            }
            lastJetpackPress = Time.unscaledTime;
            JetpackSwitchActivated?.Invoke();
        }
        private void OnJetpackSwitchPressed(ActivateEventArgs args) => PressJetpack(args.interactorObject, false);
        private void OnJetpackSwitchSelected(SelectEnterEventArgs args) => PressJetpack(args.interactorObject, true);

        /// <summary>穿戴飞天舱外服躯干（带 0.35s 过渡压暗与锁扣音效）。</summary>
        public void EquipSuit()
        {
            if (IsSuitWorn || isEquippingSuit) return;
            if (gameObject.activeInHierarchy && screenFader != null)
            {
                StartCoroutine(EquipSuitRoutine());
            }
            else
            {
                ApplySuitEquipped();
            }
        }

        private IEnumerator EquipSuitRoutine()
        {
            isEquippingSuit = true;
            audioAtmosphere?.PlaySuitLatch();
            yield return screenFader.DipToBlack(equipFadeHalfDuration, ApplySuitEquipped);
            isEquippingSuit = false;
        }

        private void ApplySuitEquipped()
        {
            if (currentState < EVASuitState.SuitWorn)
            {
                currentState = EVASuitState.SuitWorn;
                ApplyVisualStateImmediate();
                audioAtmosphere?.PlayBoneConductionTap(null, 0.35f, 0.14f);
                SuitStateChanged?.Invoke(currentState);
                Debug.Log("[EVASuit] 已穿戴飞天舱外航天服躯干与增压手套。");
            }
        }

        /// <summary>佩戴头盔（若尚未穿躯干，自动一并着装防卡关）。</summary>
        public void EquipHelmet()
        {
            if (IsHelmetOn) return;

            // 先释放抓取选择，防止头盔隐藏时手部残留选择态
            if (helmetPropGrab != null && helmetPropGrab.isSelected && helmetPropGrab.interactionManager != null)
            {
                helmetPropGrab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)helmetPropGrab);
            }

            currentState = EVASuitState.HelmetOn;
            ApplyVisualStateImmediate();
            audioAtmosphere?.PlayHelmetLock();
            audioAtmosphere?.SetHelmetInternalAudio(true);
            audioAtmosphere?.PlayBoneConductionTap(null, 0.48f, 0.18f);
            SuitStateChanged?.Invoke(currentState);
            Debug.Log("[EVASuit] 头盔气密锁环已闭合，面窗 HUD 与头盔循环声已启动。");
        }

        /// <summary>答辩快捷演示：一步完成躯干与头盔穿戴。</summary>
        public void EquipAllImmediate()
        {
            if (helmetPropGrab != null && helmetPropGrab.isSelected && helmetPropGrab.interactionManager != null)
            {
                helmetPropGrab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)helmetPropGrab);
            }

            currentState = EVASuitState.HelmetOn;
            ApplyVisualStateImmediate();
            audioAtmosphere?.PlayHelmetLock();
            audioAtmosphere?.SetHelmetInternalAudio(true);
            SuitStateChanged?.Invoke(currentState);
        }

        /// <summary>返舱复压后脱下头盔与航天服，恢复舱内常态与展示架。</summary>
        public void UnequipAll()
        {
            currentState = EVASuitState.Unworn;
            goldVisorDown = false;
            goldVisorBlend = 0f;
            ApplyGoldVisorRotation();

            if (helmetPropRoot != null && helmetSpawnCaptured)
            {
                helmetPropRoot.transform.SetParent(helmetSpawnParent, false);
                helmetPropRoot.transform.localPosition = helmetSpawnPos;
                helmetPropRoot.transform.localRotation = helmetSpawnRot;
                var rb = helmetPropRoot.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
            }

            ApplyVisualStateImmediate();
            audioAtmosphere?.SetHelmetInternalAudio(false);
            audioAtmosphere?.PlaySuitLatch();
            SuitStateChanged?.Invoke(currentState);
            Debug.Log("[EVASuit] 已脱下头盔与舱外服，恢复舱内常态。");
        }

        public void ToggleGoldVisor() => SetGoldVisorDown(!goldVisorDown);

        public void SetGoldVisorDown(bool down, bool immediate = false)
        {
            if (!IsHelmetOn && down) return;
            goldVisorDown = down;
            if (immediate)
            {
                goldVisorBlend = down ? 1f : 0f;
                ApplyGoldVisorRotation();
            }
            audioAtmosphere?.PlayVisorClick();
            GoldVisorToggled?.Invoke(goldVisorDown);
        }

        private void ApplyGoldVisorRotation()
        {
            if (goldVisorPivot == null || !goldVisorRotCaptured) return;
            Quaternion downRot = goldVisorUpRot * Quaternion.Euler(goldVisorDownLocalEulerOffset);
            goldVisorPivot.localRotation = Quaternion.Slerp(goldVisorUpRot, downRot, goldVisorBlend);
            if (goldVisorFP != null)
            {
                goldVisorFP.SetActive(IsHelmetOn && goldVisorBlend > 0.02f);
            }
        }

        private void ApplyVisualStateImmediate()
        {
            bool worn = IsSuitWorn;
            bool helmet = IsHelmetOn;

            if (suitDisplayRoot != null) suitDisplayRoot.SetActive(!worn);
            if (helmetPropRoot != null) helmetPropRoot.SetActive(!helmet);

            if (gloveLeft != null) gloveLeft.SetActive(worn);
            if (gloveRight != null) gloveRight.SetActive(worn);
            if (chestDcmFP != null)
            {
                bool lookDown = mainCamera != null && Vector3.Dot(mainCamera.forward, Vector3.down) >= ChestLookDownDot;
                chestDcmFP.gameObject.SetActive(worn && (UsesSuitHarness || lookDown));
            }
            if (visorFrameFP != null) visorFrameFP.SetActive(helmet);
            if (goldVisorFP != null) goldVisorFP.SetActive(helmet && goldVisorBlend > 0.02f);

            ApplyJetpackSwitchState();
            SetDefaultControllerModelsVisible(!worn);
        }

        private void SetDefaultControllerModelsVisible(bool visible)
        {
            if (leftController != null && leftController.model != null && leftController.model.gameObject.activeSelf != visible)
            {
                leftController.model.gameObject.SetActive(visible);
            }
            if (rightController != null && rightController.model != null && rightController.model.gameObject.activeSelf != visible)
            {
                rightController.model.gameObject.SetActive(visible);
            }
        }
    }
}

