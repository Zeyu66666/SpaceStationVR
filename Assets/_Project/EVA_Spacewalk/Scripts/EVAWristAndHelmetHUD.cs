using TMPro;
using SpaceStationVR.Dawn;
using UnityEngine;
using System.Linq;
using UnityEngine.UI;

namespace SpaceStationVR.EVA
{
    /// <summary>
    /// 统一驱动三处 EVA 信息面板。
    /// 1. 头盔显示服内参数、舱压或安全绳用量与告警。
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
        private EVAStage4Controller stage4;
        [SerializeField] private Transform playerRig;

        [Header("头盔 HUD 节点")]
        [SerializeField] private GameObject helmetHudCanvas;
        [SerializeField] private TMP_Text helmetLeftStatsText;
        [SerializeField] private TMP_Text helmetRightStatsText;
        [SerializeField] private TMP_Text helmetAlertText;
        private GameObject helmetAlertBar;
        private bool wristRaised;
        public bool WristRaised => wristRaised;
        public GameObject WristHudCanvasPublic => wristHudCanvas;
        public TMP_Text WristChecklistTextPublic => wristChecklistText;
        private Vector3 wristHomeLocalPos;
        private Quaternion wristHomeLocalRot;
        private bool wristHomeSaved;
        private Transform wristHomeParent;
        private int wristHomeSibling;
        private Transform wristRaiseRoot;
        private Vector3 wristHomeLocalScale;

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
        private EVADesktopPreviewController desktopPreview;
        private Renderer[] wristChips;
        private bool wristChipsCached;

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
            if (consoleHint != null)
            {
                var title = consoleHint.transform.parent != null
                    ? consoleHint.transform.parent.Find("Text_ConsoleTitle")
                    : null;
                var titleText = title != null ? title.GetComponent<TMP_Text>() : null;
                if (titleText != null)
                {
                    titleText.text = "气闸控制";
                    titleText.fontSize = 26f;
                }
            }
        }

        RectTransform leftBox, rightBox;
        FlightVisor instrument;

        public void InstallVisor()
        {
            if(instrument!=null || !helmetLeftStatsText || !helmetRightStatsText) return;
            instrument=new FlightVisor(helmetLeftStatsText,helmetRightStatsText,helmetAlertText);
            RefreshAllUI();
        }

        public void LayoutDesktopStats(Camera cam)
        {
            if (!helmetHudCanvas || !helmetHudCanvas.activeInHierarchy) return;
            var hud = helmetHudCanvas.transform;
            if (!leftBox) leftBox = hud.Find("HUD_LeftBox") as RectTransform;
            if (!rightBox) rightBox = hud.Find("HUD_RightBox") as RectTransform;
            if (!leftBox || !rightBox) return;
            float depth = Vector3.Dot(hud.position - cam.transform.position, cam.transform.forward);
            if(depth<.02f) return;
            var corner = hud.InverseTransformPoint(cam.ViewportToWorldPoint(new Vector3(.974f,.968f,depth)));
            float x = Mathf.Max(150f, corner.x - rightBox.rect.width * .5f);
            float y = corner.y - rightBox.rect.height * .5f;
            leftBox.anchoredPosition = new Vector2(-x, y);
            rightBox.anchoredPosition = new Vector2(x, y);
        }

        private void LateUpdate()
        {
            if (wristHudCanvas == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            var t = wristHudCanvas.transform;
            if (!wristHomeSaved)
            {
                wristHomeParent = t.parent;
                wristHomeSibling = t.GetSiblingIndex();
                wristHomeLocalPos = t.localPosition;
                wristHomeLocalRot = t.localRotation;
                wristHomeLocalScale = t.localScale;
                wristHomeSaved = true;
            }
            if (UnityEngine.XR.XRSettings.isDeviceActive)
            {
                if (wristRaised)
                {
                    if (wristHomeParent != null && t.parent != wristHomeParent)
                    {
                        t.SetParent(wristHomeParent, false);
                        t.SetSiblingIndex(wristHomeSibling);
                    }
                    t.localPosition = wristHomeLocalPos;
                    t.localRotation = wristHomeLocalRot;
                }
                return;
            }
            LayoutDesktopStats(cam);
            if (wristRaised)
            {
                if (wristHomeParent != null && t.parent == wristHomeParent)
                    wristHomeSibling = t.GetSiblingIndex();
                if (!wristHudCanvas.activeInHierarchy)
                {
                    if (wristRaiseRoot == null)
                    {
                        var root = new GameObject("EVA_WristHud_RaiseRoot");
                        wristRaiseRoot = root.transform;
                    }
                    t.SetParent(wristRaiseRoot, true);
                    t.gameObject.SetActive(true);
                }
                t.position = cam.transform.position + cam.transform.forward * .54f + cam.transform.right * .11f + Vector3.down * .10f;
                t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
                t.localScale = wristHomeLocalScale * 1.86f;
            }
            else
            {
                if (wristHomeParent != null && t.parent != wristHomeParent)
                {
                    t.SetParent(wristHomeParent, false);
                    t.SetSiblingIndex(wristHomeSibling);
                }
                t.localPosition = wristHomeLocalPos;
                t.localRotation = wristHomeLocalRot;
                t.localScale = wristHomeLocalScale;
            }
        }

        public void SetWristRaised(bool raised)
        {
            wristRaised = raised;
            if (wristHudCanvas != null)
            {
                bool show = wristRaised || !DesktopMode;
                if (wristHudCanvas.activeSelf != show) wristHudCanvas.SetActive(show);
            }
            if (DesktopMode) SetWristChips(wristRaised);
            RefreshAllUI();
        }

        private void Awake()
        {
            WireWristButtons();
            EnsureConsoleTitle();
            RefreshAllUI();
        }

        private void EnsureConsoleTitle()
        {
            if (consoleHintText == null) return;
            var parent = consoleHintText.transform.parent;
            var title = parent != null ? parent.Find("Text_ConsoleTitle") : null;
            if(parent && parent.TryGetComponent<Image>(out var panel))
            {
                FlightPanel.Skin(panel,FlightPanel.Case,1.72f);
                panel.color=Color.white;
                foreach(var item in parent.GetComponentsInChildren<TMP_Text>(true))
                {
                    item.font=DawnFonts.Get();
                    item.enableAutoSizing=true;
                    item.fontSizeMin=19;
                    item.fontSizeMax=item.name=="Text_ConsolePressure"?34:25;
                    item.rectTransform.sizeDelta=new Vector2(458,45);
                }
                FlightPanel.Icon(parent,FlightPanel.Symbol.Exit,-107,60,36,OrbitView.Ice);
            }
            var titleText = title != null ? title.GetComponent<TMP_Text>() : null;
            if (titleText == null) return;
            titleText.text = "气闸控制";
            titleText.fontSize = 26f;
            consoleHintText.fontSize = 28f;
            consoleHintText.rectTransform.anchoredPosition = new Vector2(0f, -51f);
        }

        void RefreshOnToggle(bool _) => RefreshAllUI();

        private void OnEnable()
        {
            if (suitController != null) suitController.SuitStateChanged += OnSuitChanged;
            if (airlockSequence != null)
            {
                airlockSequence.AirlockStateChanged += OnAirlockChanged;
                airlockSequence.StatusBannerChanged += OnBannerChanged;
            }
            if (inspectController != null) inspectController.InspectionStateChanged += RefreshAllUI;
            if (safetyTether != null) safetyTether.WarningStateChanged += RefreshOnToggle;
            if (spaceLocomotion != null) spaceLocomotion.JetpackModeChanged += RefreshOnToggle;
            if (roboticArmRide != null) roboticArmRide.RideStateChanged += RefreshOnToggle;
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
            if (safetyTether != null) safetyTether.WarningStateChanged -= RefreshOnToggle;
            if (spaceLocomotion != null) spaceLocomotion.JetpackModeChanged -= RefreshOnToggle;
            if (roboticArmRide != null) roboticArmRide.RideStateChanged -= RefreshOnToggle;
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

        public void SetStage4(EVAStage4Controller s)
        {
            stage4 = s;
            RefreshAllUI();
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
                        airlockSequence.RequestNormalReturn();
                    }
                    else if (airlockSequence && airlockSequence.CurrentState == EVAAirlockState.PressurizedIndoors)
                    {
                        suitController?.UnequipAll();
                    }
                });
            }
        }

        private void OnClickArmTour()
        {
            if (roboticArmRide == null || airlockSequence == null || !airlockSequence.IsOutside) return;
            if (stage4 == null) stage4 = FindObjectOfType<EVAStage4Controller>();
            if (stage4 != null)
            {
                stage4.ToggleTourFromShortcut();
                return;
            }
            if (roboticArmRide.IsRiding) roboticArmRide.AbortTourAndReturn();
        }

        internal void StowDesktopWrist()
        {
            if (wristRaised && DesktopMode) desktopPreview.SetWristRaised(false);
        }

        private void OnSuitChanged(EVASuitState _)
        {
            if (!suitController || !suitController.IsHelmetOn) StowDesktopWrist();
            RefreshAllUI();
        }

        private void OnAirlockChanged(EVAAirlockState state)
        {
            if (state == EVAAirlockState.Transitioning) StowDesktopWrist();
            RefreshAllUI();
        }
        private void OnBannerChanged(string _, bool __) => RefreshAllUI();

        static string Mark(bool done, string text) =>
            "<color=#" + (done ? "79E6A8" : "FFC857") + ">" + text + "</color>";

        static string ShortStatus(string value, string fallback)
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            int split = value.LastIndexOf('·');
            string s = (split >= 0 ? value.Substring(split + 1) : value).Trim();
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        bool DesktopMode
        {
            get
            {
                if (desktopPreview == null) desktopPreview = FindObjectOfType<EVADesktopPreviewController>();
                return desktopPreview != null && desktopPreview.IsDesktopPreviewActive;
            }
        }

        void SetWristChips(bool visible)
        {
            if (!wristChipsCached)
            {
                var list = new System.Collections.Generic.List<Renderer>();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                    if (r != null && (r.name.Contains("WristMirror") || r.name.Contains("WristChecklist")))
                        list.Add(r);
                foreach (var r in FindObjectsOfType<Renderer>(true))
                    if (r != null && (r.name.Contains("WristMirror") || r.name.Contains("WristChecklist")))
                        if (!list.Contains(r)) list.Add(r);
                wristChips = list.ToArray();
                wristChipsCached = true;
            }
            foreach (var r in wristChips) if (r != null) r.enabled = visible;
        }
        public void RefreshAllUI()
        {
            if (wristHudCanvas == null)
            {
                var found = FindObjectsOfType<Transform>(true).FirstOrDefault(t => t != null && t.name == "EVA_WristHUD_Canvas");
                if (found != null) wristHudCanvas = found.gameObject;
            }
            bool helmetOn = suitController != null && suitController.IsHelmetOn;
            bool suitWorn = suitController != null && suitController.IsSuitWorn;
            bool outside = airlockSequence != null && airlockSequence.IsOutside;
            float kpa = airlockSequence != null ? airlockSequence.AirlockPressureKpa : 101.3f;

            if (helmetHudCanvas != null) helmetHudCanvas.SetActive(helmetOn);
            if (helmetAlertText != null)
            {
                bool returnPrompt = stage4 != null && stage4.ReturnPromptOpen;
                helmetAlertText.gameObject.SetActive(helmetOn && !returnPrompt);
                if (helmetAlertBar == null)
                {
                    var bt = helmetAlertText.transform;
                    for (int i = 0; i < 3 && bt != null; i++)
                    {
                        if (bt.name.Contains("AlertBar")) { helmetAlertBar = bt.gameObject; break; }
                        bt = bt.parent;
                    }
                }
                if (helmetAlertBar != null)
                    helmetAlertBar.SetActive(helmetOn && !returnPrompt && !string.IsNullOrEmpty(helmetAlertText.text));
            }
            if (wristHudCanvas != null)
            {
                // Desktop play: the wrist tablet only appears while it is deliberately raised (V).
                // In VR the physical wrist display stays available as before.
                bool desktop = DesktopMode;
                bool showWrist = suitWorn && (!desktop || wristRaised);
                if (wristHudCanvas.activeSelf != showWrist) wristHudCanvas.SetActive(showWrist);
                // The desktop pose is supplied by LateUpdate. Its detached
                // canvas must not re-enable XR controller objects or their inputs.
                if (desktop) SetWristChips(wristRaised && suitWorn);
            }

            if (helmetOn)
            {
                int bpm = outside ? 82 + Mathf.RoundToInt(Mathf.Sin(Time.time * 0.7f) * 3f) : 76;
                if (instrument!=null)
                {
                    instrument.Read(outside,safetyTether,kpa,suitController.IsGoldVisorDown,bpm);
                }
                else if (helmetLeftStatsText != null)
                {
                    helmetLeftStatsText.text =
                        $"氧量 100%\n服内压 40.0 kPa\n心率 {bpm} bpm";
                }
                if (instrument==null && helmetRightStatsText != null)
                {
                    string extTemp = outside ? "舱外  /  真空" : "气温  22°C";
                    string visorStr = suitController.IsGoldVisorDown ? "滤光已开" : "滤光已关";
                    string tetherStr = (outside && safetyTether != null)
                        ? $"安全绳 {safetyTether.CurrentDistance:F1}m"
                        : $"气闸 {kpa:F1} kPa";
                    helmetRightStatsText.color = outside && safetyTether && safetyTether.IsWarning
                        ? new Color(1f, .77f, .32f) : new Color(.78f, .94f, 1f);
                    helmetRightStatsText.text = $"{extTemp}\n{tetherStr}\n{visorStr}";
                }
                if (helmetAlertText != null)
                {
                    if (outside && safetyTether != null && safetyTether.IsWarning &&
                        (!DesktopMode || safetyTether.MaxTetherLength - safetyTether.CurrentDistance <= .9f))
                    {
                        helmetAlertText.color = OrbitView.Coral;
                        // The last rail is close to the line limit. Keep the distance
                        // visible without directing the player back before docking.
                        var traverse=OrbitTraverse.Current;
                        string action=DesktopMode ? "按 B 收绳" : "抬腕收绳";
                        if(DesktopMode && traverse && !safetyTether.IsReeling && !safetyTether.IsClamped)
                        {
                            if(traverse.NearDockRail) action="F 借力停靠";
                            else if(traverse.AtDockPanel) action="点击锁止，保持 1 秒";
                        }
                        helmetAlertText.text = $"绳长告警   {safetyTether.CurrentDistance:F1} m     "+action;
                    }
                    else
                    {
                        // 前置条件由气闸控制台短状态承担；头盔底条只保留真实安全告警，避免陈旧红字。
                        helmetAlertText.text = "";
                    }
                }
            }

            if (helmetAlertBar != null && helmetAlertText != null)
                helmetAlertBar.SetActive(helmetOn && !(stage4 != null && stage4.ReturnPromptOpen) && !string.IsNullOrEmpty(helmetAlertText.text));
            if (wristChecklistText != null)
            {
                bool d0 = inspectController != null && inspectController.IsCompleted(0);
                bool d1 = inspectController != null && inspectController.IsCompleted(1);
                bool d2 = inspectController != null && inspectController.IsCompleted(2);
                string c0 = d0 ? "已锁止" : (stage4 != null ? ShortStatus(stage4.ArmStatus, "待停靠") : "待停靠");
                string c1 = d1 ? "A 路稳定" : (stage4 != null ? ShortStatus(stage4.SolarStatus, "待复核") : "待复核");
                string c2 = d2 ? "已复位" : (stage4 != null ? ShortStatus(stage4.ThermalStatus, "待打开") : "待打开");
                string jet = (spaceLocomotion != null && spaceLocomotion.IsJetpackEnabled) ? "开" : "关";
                string arm = (roboticArmRide != null && roboticArmRide.IsRiding) ? "巡游中" : (stage4 != null && stage4.ArmLocked ? "已停靠" : "待命");
                int done = inspectController != null ? inspectController.CompletedCount : 0;
                wristChecklistText.text =
                    $"<color=#96C8D6>巡检 {done}/3     喷气 {jet}    机械臂 {arm}</color>\n"+
                    $"01   机械臂脚限位<pos=57%>{Mark(d0,c0)}\n"+
                    $"02   太阳翼主路<pos=57%>{Mark(d1,c1)}\n"+
                    $"03   散热器百叶<pos=57%>{Mark(d2,c2)}";
                bool occupied = roboticArmRide && roboticArmRide.IsRiding;
                bool busy = safetyTether && safetyTether.IsReeling || airlockSequence && airlockSequence.ReturningToPort;
                if (btnReelBack) btnReelBack.interactable = outside && !busy && !occupied;
                if (btnToggleJetpack) btnToggleJetpack.interactable = outside && !busy && !occupied;
                if (btnArmTour != null)
                {
                    var t = btnArmTour.GetComponentInChildren<TMP_Text>(true);
                    if (t != null) t.text = (roboticArmRide != null && roboticArmRide.IsRiding) ? "结束巡游，返回原位" : "机械臂巡游一圈后返回";
                    btnArmTour.interactable = outside && !busy && (stage4 == null || stage4.ArmLocked || occupied)
                        && !(roboticArmRide && roboticArmRide.Docking);
                }
                if (btnReturnAirlock != null)
                {
                    var img = btnReturnAirlock.GetComponent<UnityEngine.UI.Image>();
                    if(img && img.sprite) img.color=done>=3 ? new Color(.77f,1f,.83f):Color.white;
                    var label=btnReturnAirlock.GetComponentInChildren<TMP_Text>(true);
                    bool approach=airlockSequence && airlockSequence.ReturningToPort;
                    btnReturnAirlock.interactable=outside ? !approach :
                        airlockSequence && airlockSequence.CurrentState==EVAAirlockState.PressurizedIndoors;
                    if(label) label.text=outside?(approach?"返航中":"返回气闸"):"卸下装备";
                }
            }

            if (consolePressureText != null)
            {
                string tag = kpa <= 0.5f ? "真空" : (kpa >= 100f ? "常压" : "变气压");
                consolePressureText.text = $"{kpa:F1} kPa · {tag}";
            }

            if (consoleHintText != null && airlockSequence != null)
            {
                string status = airlockSequence.ConsoleStatus;
                consoleHintText.color = status.StartsWith("缺少") || status.Contains("不出舱")
                    ? new Color(1f, 0.66f, 0.30f, 1f)
                    : (status.Contains("就绪") || status.Contains("出舱口")
                        ? new Color(0.42f, 1f, 0.66f, 1f)
                        : new Color(0.62f, 0.94f, 1f, 1f));
                consoleHintText.fontSize = 28f;
                consoleHintText.text = status;
            }
        }
    }
}


