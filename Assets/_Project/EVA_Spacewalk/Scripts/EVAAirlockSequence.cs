using System;
using System.Collections;
using StarPatrol.UI;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.EVA
{
    public enum EVAAirlockState
    {
        PressurizedIndoors = 0,
        Depressurizing = 1,
        DepressurizedIndoors = 2,
        Transitioning = 3,
        OutsideEVA = 4,
        Repressurizing = 5
    }

    /// <summary>
    /// 气闸泄压、真空静音、舱内/舱外互斥切换与返舱复压全流程总控：
    /// - 仅可选订阅 StationMissionManager.OnAllFixedEvent 解锁正式出舱，绝不修改 B/C/D 脚本；
    /// - 同时保留 EVA_Btn_QuickEVA（10 秒答辩直达按钮）随时演示穿盔出舱；
    /// - 出舱瞬间严格禁用 SpaceStation_Interior、启用 SpaceStation_Exterior（稳保 Pico Neo 3 72 FPS）。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVAAirlockSequence : MonoBehaviour
    {
        [Header("内外舱根节点（互斥显隐保 72 FPS）")]
        [SerializeField] private GameObject spaceStationInterior;
        [SerializeField] private GameObject spaceStationExterior;
        [SerializeField] private Transform playerRig;

        [Header("气闸控制台按钮与铰链")]
        [SerializeField] private XRBaseInteractable depressurizeButton;
        [SerializeField] private XRBaseInteractable repressurizeButton;
        [SerializeField] private XRBaseInteractable quickEvaButton;
        [SerializeField] private Transform innerHatchHinge;
        [SerializeField] private Transform outerCapHinge;
        [SerializeField] private Transform exteriorSpawnPoint;
        [SerializeField] private Transform interiorReturnPoint;
        [SerializeField] private Light nodeHubLight;

        [Header("EVA 子系统")]
        [SerializeField] private EVASuitController suitController;
        [SerializeField] private EVASpaceLocomotion spaceLocomotion;
        [SerializeField] private EVASafetyTether safetyTether;
        [SerializeField] private EVARoboticArmRide roboticArmRide;
        [SerializeField] private EVAInspectController inspectController;
        [SerializeField] private EVAAudioAtmosphere audioAtmosphere;
        [SerializeField] private EVAScreenFader screenFader;

        [Header("流程参数")]
        [Tooltip("勾选时正式泄压需先完成三站主线维修；EVA_Btn_QuickEVA 始终可用")]
        [SerializeField] private bool requireMainMissionForFormalEVA = false;
        [SerializeField] private float depressurizeDuration = 3.5f;
        [SerializeField] private float repressurizeDuration = 2.8f;
        [SerializeField] private float fadeHalfDuration = 0.30f;
        [SerializeField] private Vector3 innerHatchOpenEulerOffset = new Vector3(0f, 110f, 0f);
        [SerializeField] private Vector3 outerCapOpenEulerOffset = new Vector3(0f, 110f, 0f);
        [SerializeField] private Color amberWarningColor = new Color(1.0f, 0.58f, 0.08f, 1f);

        private EVAAirlockState currentState = EVAAirlockState.PressurizedIndoors;
        private float airlockPressureKpa = 101.3f;
        private bool missionUnlocked = true;
        private string statusBanner = "请穿戴飞天舱外服与头盔";
        private bool isAlertBanner;
        private Coroutine activeSequence;

        private Quaternion innerHatchClosedRot;
        private Quaternion outerCapClosedRot;
        private bool hingesCaptured;
        private Color cachedNodeLightColor;
        private float cachedNodeLightIntensity;
        private bool nodeLightCaptured;

        public EVAAirlockState CurrentState => currentState;
        public float AirlockPressureKpa => airlockPressureKpa;
        public bool IsOutside => currentState == EVAAirlockState.OutsideEVA;
        public bool IsMissionUnlocked => missionUnlocked;
        public string StatusBanner => statusBanner;
        public bool IsAlertBanner => isAlertBanner;

        public event Action<EVAAirlockState> AirlockStateChanged;
        public event Action<string, bool> StatusBannerChanged;

        public void BindSceneRefs(
            GameObject interior,
            GameObject exterior,
            Transform rig,
            XRBaseInteractable btnDepress,
            XRBaseInteractable btnRepress,
            XRBaseInteractable btnQuick,
            Transform innerHinge,
            Transform outerHinge,
            Transform extSpawn,
            Transform intReturn,
            Light nodeLight,
            EVASuitController suit,
            EVASpaceLocomotion loco,
            EVASafetyTether tether,
            EVARoboticArmRide armRide,
            EVAInspectController inspect,
            EVAAudioAtmosphere audio,
            EVAScreenFader fader)
        {
            spaceStationInterior = interior;
            spaceStationExterior = exterior;
            playerRig = rig;
            depressurizeButton = btnDepress;
            repressurizeButton = btnRepress;
            quickEvaButton = btnQuick;
            innerHatchHinge = innerHinge;
            outerCapHinge = outerHinge;
            exteriorSpawnPoint = extSpawn;
            interiorReturnPoint = intReturn;
            nodeHubLight = nodeLight;
            suitController = suit;
            spaceLocomotion = loco;
            safetyTether = tether;
            roboticArmRide = armRide;
            inspectController = inspect;
            audioAtmosphere = audio;
            screenFader = fader;
        }

        private void Awake()
        {
            CaptureInitialRefs();

            var mission = FindObjectOfType<StationMissionManager>();
            if (mission != null && requireMainMissionForFormalEVA)
            {
                missionUnlocked = mission.IsAllFixed;
                mission.OnAllFixedEvent.AddListener(UnlockFormalEVA);
                mission.OnMissionResetEvent.AddListener(OnMissionReset);
            }
            else
            {
                missionUnlocked = true;
            }

            // 初始确保舱内激活、舱外隐藏
            if (spaceStationInterior != null) spaceStationInterior.SetActive(true);
            if (spaceStationExterior != null) spaceStationExterior.SetActive(false);
        }

        private void OnEnable()
        {
            if (depressurizeButton != null)
            {
                depressurizeButton.activated.AddListener(OnDepressurizePressed);
                depressurizeButton.selectEntered.AddListener(OnDepressurizeSelected);
            }
            if (repressurizeButton != null)
            {
                repressurizeButton.activated.AddListener(OnRepressurizePressed);
                repressurizeButton.selectEntered.AddListener(OnRepressurizeSelected);
            }
            if (quickEvaButton != null)
            {
                quickEvaButton.activated.AddListener(OnQuickEvaPressed);
                quickEvaButton.selectEntered.AddListener(OnQuickEvaSelected);
            }
            if (spaceLocomotion != null)
            {
                spaceLocomotion.AirlockLadderExitRequested += OnLadderExitRequested;
                spaceLocomotion.AirlockReturnRequested += OnExteriorReturnRequested;
            }
            if (suitController != null)
            {
                suitController.JetpackSwitchActivated += OnChestJetpackSwitch;
            }
        }

        private void OnDisable()
        {
            if (depressurizeButton != null)
            {
                depressurizeButton.activated.RemoveListener(OnDepressurizePressed);
                depressurizeButton.selectEntered.RemoveListener(OnDepressurizeSelected);
            }
            if (repressurizeButton != null)
            {
                repressurizeButton.activated.RemoveListener(OnRepressurizePressed);
                repressurizeButton.selectEntered.RemoveListener(OnRepressurizeSelected);
            }
            if (quickEvaButton != null)
            {
                quickEvaButton.activated.RemoveListener(OnQuickEvaPressed);
                quickEvaButton.selectEntered.RemoveListener(OnQuickEvaSelected);
            }
            if (spaceLocomotion != null)
            {
                spaceLocomotion.AirlockLadderExitRequested -= OnLadderExitRequested;
                spaceLocomotion.AirlockReturnRequested -= OnExteriorReturnRequested;
            }
            if (suitController != null)
            {
                suitController.JetpackSwitchActivated -= OnChestJetpackSwitch;
            }
        }

        private void CaptureInitialRefs()
        {
            if (!hingesCaptured)
            {
                if (innerHatchHinge != null) innerHatchClosedRot = innerHatchHinge.localRotation;
                if (outerCapHinge != null) outerCapClosedRot = outerCapHinge.localRotation;
                hingesCaptured = true;
            }

            if (nodeHubLight != null && !nodeLightCaptured)
            {
                cachedNodeLightColor = nodeHubLight.color;
                cachedNodeLightIntensity = nodeHubLight.intensity;
                nodeLightCaptured = true;
            }
        }

        private void UnlockFormalEVA()
        {
            missionUnlocked = true;
            SetBanner("节点气闸已解锁舱外巡检权限", alert: false);
        }

        private void OnMissionReset()
        {
            if (requireMainMissionForFormalEVA) missionUnlocked = false;
        }

        private void OnDepressurizePressed(ActivateEventArgs _) => TryStartDepressurize();
        private void OnDepressurizeSelected(SelectEnterEventArgs _) => TryStartDepressurize();
        private void OnRepressurizePressed(ActivateEventArgs _) => TryReturnAndRepressurize();
        private void OnRepressurizeSelected(SelectEnterEventArgs _) => TryReturnAndRepressurize();
        private void OnQuickEvaPressed(ActivateEventArgs _) => StartQuickEVADemo();
        private void OnQuickEvaSelected(SelectEnterEventArgs _) => StartQuickEVADemo();

        private void OnLadderExitRequested()
        {
            if (currentState == EVAAirlockState.DepressurizedIndoors)
            {
                TryExitToExterior();
            }
            else if (currentState == EVAAirlockState.PressurizedIndoors)
            {
                SetBanner("请先在气闸控制台完成泄压", alert: true);
            }
        }

        private void OnExteriorReturnRequested()
        {
            TryReturnAndRepressurize();
        }

        private void OnChestJetpackSwitch()
        {
            if (IsOutside) spaceLocomotion?.ToggleJetpack();
        }

        /// <summary>触发阶段 2 气闸泄压（未戴头盔时阻断并红字提示）。</summary>
        public bool TryStartDepressurize(float? overrideDuration = null)
        {
            if (currentState != EVAAirlockState.PressurizedIndoors || activeSequence != null) return false;

            if (suitController == null || !suitController.IsHelmetOn)
            {
                SetBanner("请先佩戴舱外服头盔", alert: true);
                audioAtmosphere?.PlayBoneConductionTap(null, 0.55f, 0.22f);
                Debug.LogWarning("[EVAAirlock] 阻断泄压：请先佩戴舱外服头盔。");
                return false;
            }

            if (requireMainMissionForFormalEVA && !missionUnlocked)
            {
                SetBanner("请先完成舱内维修或点蓝色快捷出舱", alert: true);
                return false;
            }

            activeSequence = StartCoroutine(DepressurizeRoutine(overrideDuration ?? depressurizeDuration));
            return true;
        }

        /// <summary>触发阶段 3 穿门出舱（黑屏 0.6s 完成内外舱互斥切换）。</summary>
        public bool TryExitToExterior(float? overrideFadeHalf = null)
        {
            if (currentState != EVAAirlockState.DepressurizedIndoors || activeSequence != null) return false;
            activeSequence = StartCoroutine(ExitToExteriorRoutine(overrideFadeHalf ?? fadeHalfDuration));
            return true;
        }

        /// <summary>触发阶段 4 返舱复压并恢复舱内常压环境。</summary>
        public bool TryReturnAndRepressurize(float? overrideDuration = null, float? overrideFadeHalf = null)
        {
            if (activeSequence != null) return false;
            if (currentState == EVAAirlockState.OutsideEVA || currentState == EVAAirlockState.DepressurizedIndoors)
            {
                activeSequence = StartCoroutine(ReturnAndRepressurizeRoutine(
                    overrideDuration ?? repressurizeDuration,
                    overrideFadeHalf ?? fadeHalfDuration));
                return true;
            }
            return false;
        }

        /// <summary>答辩 10 秒快捷通道：一键穿全套 → 快速泄压 → 直接出舱。</summary>
        public void StartQuickEVADemo(float depressSec = 0.6f, float fadeHalfSec = 0.20f)
        {
            if (activeSequence != null) return;
            if (currentState == EVAAirlockState.OutsideEVA) return;
            activeSequence = StartCoroutine(QuickEVARoutine(depressSec, fadeHalfSec));
        }

        private IEnumerator QuickEVARoutine(float depressSec, float fadeHalfSec)
        {
            missionUnlocked = true;
            suitController?.EquipAllImmediate();
            if (currentState == EVAAirlockState.PressurizedIndoors)
            {
                yield return DepressurizeRoutine(depressSec);
            }
            if (currentState == EVAAirlockState.DepressurizedIndoors)
            {
                yield return ExitToExteriorRoutine(fadeHalfSec);
            }
            activeSequence = null;
        }

        private IEnumerator DepressurizeRoutine(float duration)
        {
            CaptureInitialRefs();
            SetState(EVAAirlockState.Depressurizing);
            SetBanner("气闸泄压中 · 正在抽空舱室空气", alert: false);
            audioAtmosphere?.PlayDepressurize();

            float elapsed = 0f;
            float safeDur = Mathf.Max(0.05f, duration);
            while (elapsed < safeDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / safeDur);
                airlockPressureKpa = Mathf.Lerp(101.3f, 0f, t);
                audioAtmosphere?.SetCabinPressureFactor(1f - t);

                // 节点舱琥珀警示闪烁
                if (nodeHubLight != null)
                {
                    float pulse = 0.65f + 0.35f * Mathf.Sin(elapsed * 9f);
                    nodeHubLight.color = amberWarningColor;
                    nodeHubLight.intensity = Mathf.Max(1.2f, cachedNodeLightIntensity) * pulse;
                }
                yield return null;
            }

            airlockPressureKpa = 0f;
            audioAtmosphere?.SetCabinPressureFactor(0f);

            // 旋转打开天顶气闸内门与外部捕获盖
            yield return AnimateHatches(open: true, duration: Mathf.Min(1.2f, safeDur * 0.4f));

            SetState(EVAAirlockState.DepressurizedIndoors);
            SetBanner("真空就绪（0.0 kPa）· 点击爬梯出舱", alert: false);
            activeSequence = null;
            Debug.Log("[EVAAirlock] 泄压完成（0.0 kPa），天顶气闸已开启。");
        }

        private IEnumerator ExitToExteriorRoutine(float halfFade)
        {
            SetState(EVAAirlockState.Transitioning);
            SetBanner("正在通过天顶气闸进入太空", alert: false);

            Action swapToExterior = () =>
            {
                if (spaceStationInterior != null) spaceStationInterior.SetActive(false);
                if (spaceStationExterior != null) spaceStationExterior.SetActive(true);

                // 舱外外盖保持翻开状态
                if (outerCapHinge != null && hingesCaptured)
                {
                    outerCapHinge.localRotation = outerCapClosedRot * Quaternion.Euler(outerCapOpenEulerOffset);
                }

                if (playerRig != null && exteriorSpawnPoint != null)
                {
                    playerRig.position = exteriorSpawnPoint.position;
                    Vector3 fwd = exteriorSpawnPoint.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.back; // 面向穹顶与地球方向 (-Z)
                    playerRig.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                }

                spaceLocomotion?.SetExteriorActive(true);
                safetyTether?.SetTetherActive(true);
                inspectController?.SetInspectionActive(true);
            };

            if (screenFader != null && halfFade > 0.001f)
            {
                yield return screenFader.DipToBlack(halfFade, swapToExterior);
            }
            else
            {
                swapToExterior();
            }

            SetState(EVAAirlockState.OutsideEVA);
            SetBanner("舱外太空漫步 · 抓金色扶手移动", alert: false);
            activeSequence = null;
            Debug.Log("[EVAAirlock] 已完成内外舱互斥切换，玩家位于舱外天顶平台。");
        }

        private IEnumerator ReturnAndRepressurizeRoutine(float duration, float halfFade)
        {
            roboticArmRide?.StopTour(resetArmPose: true);
            safetyTether?.CancelReel();

            if (currentState == EVAAirlockState.OutsideEVA)
            {
                SetState(EVAAirlockState.Transitioning);
                Action swapToInterior = () =>
                {
                    spaceLocomotion?.SetExteriorActive(false);
                    safetyTether?.SetTetherActive(false);
                    inspectController?.SetInspectionActive(false);

                    if (spaceStationExterior != null) spaceStationExterior.SetActive(false);
                    if (spaceStationInterior != null) spaceStationInterior.SetActive(true);

                    if (playerRig != null && interiorReturnPoint != null)
                    {
                        playerRig.position = interiorReturnPoint.position;
                        Vector3 fwd = interiorReturnPoint.forward;
                        fwd.y = 0f;
                        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.back;
                        playerRig.rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                    }
                };

                if (screenFader != null && halfFade > 0.001f)
                {
                    yield return screenFader.DipToBlack(halfFade, swapToInterior);
                }
                else
                {
                    swapToInterior();
                }
            }

            SetState(EVAAirlockState.Repressurizing);
            SetBanner("气闸封闭 · 正在复压至 101.3 kPa", alert: false);
            yield return AnimateHatches(open: false, duration: Mathf.Min(0.8f, duration * 0.35f));

            audioAtmosphere?.PlayRepressurize();
            float elapsed = 0f;
            float safeDur = Mathf.Max(0.05f, duration);
            while (elapsed < safeDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / safeDur);
                airlockPressureKpa = Mathf.Lerp(0f, 101.3f, t);
                audioAtmosphere?.SetCabinPressureFactor(t);
                yield return null;
            }

            airlockPressureKpa = 101.3f;
            audioAtmosphere?.RestoreAllCabinAudio();

            if (nodeHubLight != null && nodeLightCaptured)
            {
                nodeHubLight.color = cachedNodeLightColor;
                nodeHubLight.intensity = cachedNodeLightIntensity;
            }

            SetState(EVAAirlockState.PressurizedIndoors);
            SetBanner("复压完成（101.3 kPa）· 已回到常压舱室", alert: false);
            activeSequence = null;
            Debug.Log("[EVAAirlock] 返舱复压完成，已恢复常压声场与舱内渲染。");
        }

        private IEnumerator AnimateHatches(bool open, float duration)
        {
            if (!hingesCaptured) yield break;

            Quaternion innerStart = innerHatchHinge != null ? innerHatchHinge.localRotation : Quaternion.identity;
            Quaternion innerEnd = open ? innerHatchClosedRot * Quaternion.Euler(innerHatchOpenEulerOffset) : innerHatchClosedRot;
            Quaternion outerStart = outerCapHinge != null ? outerCapHinge.localRotation : Quaternion.identity;
            Quaternion outerEnd = open ? outerCapClosedRot * Quaternion.Euler(outerCapOpenEulerOffset) : outerCapClosedRot;

            float elapsed = 0f;
            float safeDur = Mathf.Max(0.05f, duration);
            while (elapsed < safeDur)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / safeDur);
                float eased = t * t * (3f - 2f * t);
                if (innerHatchHinge != null) innerHatchHinge.localRotation = Quaternion.Slerp(innerStart, innerEnd, eased);
                if (outerCapHinge != null) outerCapHinge.localRotation = Quaternion.Slerp(outerStart, outerEnd, eased);
                yield return null;
            }

            if (innerHatchHinge != null) innerHatchHinge.localRotation = innerEnd;
            if (outerCapHinge != null) outerCapHinge.localRotation = outerEnd;
        }

        private void SetState(EVAAirlockState next)
        {
            currentState = next;
            AirlockStateChanged?.Invoke(currentState);
        }

        private void SetBanner(string message, bool alert)
        {
            statusBanner = message;
            isAlertBanner = alert;
            StatusBannerChanged?.Invoke(message, alert);
        }
    }
}
