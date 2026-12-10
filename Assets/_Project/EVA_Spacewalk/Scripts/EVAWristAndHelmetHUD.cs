using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 统一驱动 3 处 EVA 信息面板（全部使用 EVA_SimHei_Dynamic_SDF 确保零缺字）：
    /// 1. 头盔内角微光 HUD（氧气 100%、服内压 40.0 kPa、心率 78 bpm、外温 -120/+110°C、气闸气压与告警）；
    /// 2. 左手腕部清单与 5 枚交互按钮（滤光镜 / 喷气 / 机械臂 / 收绳 / 返舱）；
    /// 3. 节点舱气闸控制台数字气压屏。
    /// </summary>
    [DisallowMultipleComponent]
    public class EVAWristAndHelmetHUD : MonoBehaviour
    {
        [Header("核心控制器")]
        [SerializeField] private EVASuitController suitController;
        [SerializeField] private EVAAirlockSequence airlockSequence;
        [SerializeField] private EVASpaceLocomotion spaceLocomotion;
        [SerializeField] private EVASafetyTether safetyTether;
        [SerializeField] private EVARoboticArmRide roboticArmRide;
        [SerializeField] private EVAInspectController inspectController;
        [SerializeField] private Transform playerRig;

        [Header("头盔 HUD 节点")]
        [SerializeField] private GameObject helmetHudCanvas;
        [SerializeField] private TMP_Text helmetLeftStatsText;
        [SerializeField] private TMP_Text helmetRightStatsText;
        [SerializeField] private TMP_Text helmetAlertText;

        [Header("左手腕清单与按钮")]
        [SerializeField] private GameObject wristHudCanvas;
        [SerializeField] private TMP_Text wristChecklistText;
        [SerializeField] private Button btnToggleVisor;
        [SerializeField] private Button btnToggleJetpack;
        [SerializeField] private Button btnArmTour;
        [SerializeField] private Button btnReelBack;
        [SerializeField] private Button btnReturnAirlock;

        [Header("气闸控制台显示屏")]
        [SerializeField] private TMP_Text consolePressureText;
        [SerializeField] private TMP_Text consoleHintText;

        private float refreshTimer;

        public void Bind(
            EVASuitController suit,
            EVAAirlockSequence airlock,
            EVASpaceLocomotion loco,
            EVASafetyTether tether,
            EVARoboticArmRide armRide,
            EVAInspectController inspect,
            Transform rig,
            GameObject helmetCanvas,
            TMP_Text helmetLeft,
            TMP_Text helmetRight,
            TMP_Text helmetAlert,
            GameObject wristCanvas,
            TMP_Text wristChecklist,
            Button visorBtn,
            Button jetpackBtn,
            Button armBtn,
            Button reelBtn,
            Button returnBtn,
            TMP_Text consolePressure,
            TMP_Text consoleHint)
        {
            suitController = suit;
            airlockSequence = airlock;
            spaceLocomotion = loco;
            safetyTether = tether;
            roboticArmRide = armRide;
            inspectController = inspect;
            playerRig = rig;
            helmetHudCanvas = helmetCanvas;
            helmetLeftStatsText = helmetLeft;
            helmetRightStatsText = helmetRight;
            helmetAlertText = helmetAlert;
            wristHudCanvas = wristCanvas;
            wristChecklistText = wristChecklist;
            btnToggleVisor = visorBtn;
            btnToggleJetpack = jetpackBtn;
            btnArmTour = armBtn;
            btnReelBack = reelBtn;
            btnReturnAirlock = returnBtn;
            consolePressureText = consolePressure;
            consoleHintText = consoleHint;
        }

        private void Awake()
        {
            WireWristButtons();
            RefreshAllUI();
        }

        private void OnEnable()
        {
            if (suitController != null) suitController.SuitStateChanged += OnSuitChanged;
            if (airlockSequence != null)
            {
                airlockSequence.AirlockStateChanged += OnAirlockChanged;
                airlockSequence.StatusBannerChanged += OnBannerChanged;
            }
            if (inspectController != null) inspectController.InspectionStateChanged += RefreshAllUI;
            if (safetyTether != null) safetyTether.WarningStateChanged += _ => RefreshAllUI();
            if (spaceLocomotion != null) spaceLocomotion.JetpackModeChanged += _ => RefreshAllUI();
            if (roboticArmRide != null) roboticArmRide.RideStateChanged += _ => RefreshAllUI();
        }

        private void OnDisable()
        {
            if (suitController != null) suitController.SuitStateChanged -= OnSuitChanged;
            if (airlockSequence != null)
            {
                airlockSequence.AirlockStateChanged -= OnAirlockChanged;
                airlockSequence.StatusBannerChanged -= OnBannerChanged;
            }
            if (inspectController != null) inspectController.InspectionStateChanged -= RefreshAllUI;
        }

        private void Update()
        {
            refreshTimer += Time.unscaledDeltaTime;
            if (refreshTimer >= 0.15f)
            {
                refreshTimer = 0f;
                RefreshAllUI();
            }
        }

        private void WireWristButtons()
        {
            if (btnToggleVisor != null)
            {
                btnToggleVisor.onClick.RemoveAllListeners();
                btnToggleVisor.onClick.AddListener(() => suitController?.ToggleGoldVisor());
            }
            if (btnToggleJetpack != null)
            {
                btnToggleJetpack.onClick.RemoveAllListeners();
                btnToggleJetpack.onClick.AddListener(() => spaceLocomotion?.ToggleJetpack());
            }
            if (btnArmTour != null)
            {
                btnArmTour.onClick.RemoveAllListeners();
                btnArmTour.onClick.AddListener(OnClickArmTour);
            }
            if (btnReelBack != null)
            {
                btnReelBack.onClick.RemoveAllListeners();
                btnReelBack.onClick.AddListener(() => safetyTether?.ReelBackToAirlock());
            }
            if (btnReturnAirlock != null)
            {
                btnReturnAirlock.onClick.RemoveAllListeners();
                btnReturnAirlock.onClick.AddListener(() =>
                {
                    if (airlockSequence != null && airlockSequence.IsOutside)
                    {
                        airlockSequence.TryReturnAndRepressurize();
                    }
                    else
                    {
                        suitController?.UnequipAll();
                    }
                });
            }
        }

        private void OnClickArmTour()
        {
            if (roboticArmRide == null || airlockSequence == null || !airlockSequence.IsOutside) return;
            if (roboticArmRide.IsRiding)
            {
                roboticArmRide.StopTour(resetArmPose: false);
            }
            else
            {
                inspectController?.CompleteCheckpoint(0);
                roboticArmRide.StartTour(playerRig);
            }
        }

        private void OnSuitChanged(EVASuitState _) => RefreshAllUI();
        private void OnAirlockChanged(EVAAirlockState _) => RefreshAllUI();
        private void OnBannerChanged(string _, bool __) => RefreshAllUI();

        public void RefreshAllUI()
        {
            bool helmetOn = suitController != null && suitController.IsHelmetOn;
            bool suitWorn = suitController != null && suitController.IsSuitWorn;
            bool outside = airlockSequence != null && airlockSequence.IsOutside;
            float kpa = airlockSequence != null ? airlockSequence.AirlockPressureKpa : 101.3f;

            if (helmetHudCanvas != null) helmetHudCanvas.SetActive(helmetOn);
            if (wristHudCanvas != null) wristHudCanvas.SetActive(suitWorn);

            if (helmetOn)
            {
                int bpm = outside ? 82 + Mathf.RoundToInt(Mathf.Sin(Time.time * 0.7f) * 3f) : 76;
                if (helmetLeftStatsText != null)
                {
                    helmetLeftStatsText.text =
                        $"氧气 100%\n服内压 40.0 kPa\n心率 {bpm} bpm";
                }
                if (helmetRightStatsText != null)
                {
                    string extTemp = outside ? "-120°C / +110°C" : "+22°C 舱内";
                    string visorStr = suitController.IsGoldVisorDown ? "镀金滤光: 开" : "镀金滤光: 关";
                    string tetherStr = (outside && safetyTether != null)
                        ? $"安全绳 {safetyTether.CurrentDistance:F1}m"
                        : $"气闸 {kpa:F1} kPa";
                    helmetRightStatsText.text = $"外温 {extTemp}\n{tetherStr}\n{visorStr}";
                }
                if (helmetAlertText != null)
                {
                    if (outside && safetyTether != null && safetyTether.IsWarning)
                    {
                        helmetAlertText.color = new Color(1f, 0.32f, 0.28f, 1f);
                        helmetAlertText.text = $"警告：距气闸 {safetyTether.CurrentDistance:F1}m，请注意安全绳！";
                    }
                    else if (airlockSequence != null)
                    {
                        helmetAlertText.color = airlockSequence.IsAlertBanner
                            ? new Color(1f, 0.35f, 0.30f, 1f)
                            : new Color(0.55f, 0.92f, 1f, 1f);
                        helmetAlertText.text = airlockSequence.StatusBanner;
                    }
                }
            }

            if (wristChecklistText != null)
            {
                string c0 = inspectController != null && inspectController.IsCompleted(0) ? "[完成]" : "[待检]";
                string c1 = inspectController != null && inspectController.IsCompleted(1) ? "[完成]" : "[待检]";
                string c2 = inspectController != null && inspectController.IsCompleted(2) ? "[完成]" : "[待检]";
                string jet = (spaceLocomotion != null && spaceLocomotion.IsJetpackEnabled) ? "开" : "关";
                string arm = (roboticArmRide != null && roboticArmRide.IsRiding) ? "巡游中" : "待命";
                wristChecklistText.text =
                    $"舱外巡检清单 ({(inspectController != null ? inspectController.CompletedCount : 0)}/3)\n" +
                    $"{c0} 1.天和机械臂状态\n" +
                    $"{c1} 2.太阳翼供电根部\n" +
                    $"{c2} 3.穹顶隔热盖板\n" +
                    $"喷气:{jet} | 机械臂:{arm}";
            }

            if (consolePressureText != null)
            {
                string tag = kpa <= 0.5f ? "真空" : (kpa >= 100f ? "常压" : "变气压");
                consolePressureText.text = $"{kpa:F1} kPa · {tag}";
            }

            if (consoleHintText != null && airlockSequence != null)
            {
                consoleHintText.color = airlockSequence.IsAlertBanner
                    ? new Color(1f, 0.38f, 0.32f, 1f)
                    : new Color(0.62f, 0.94f, 1f, 1f);
                consoleHintText.text = airlockSequence.StatusBanner;
            }
        }
    }
}
