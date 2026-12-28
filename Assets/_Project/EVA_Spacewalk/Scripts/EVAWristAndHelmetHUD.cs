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
        private bool vrWristOpen;
        private float desktopWristSide = 1f;
        public bool WristRaised => wristRaised;
        public bool IsVrWristOpen => vrWristOpen;
        public GameObject WristHudCanvasPublic => wristHudCanvas;
        public GameObject VrWristTogglePublic => vrWristToggleCanvas;
        public Button CloseWristButtonPublic => btnCloseWrist;
        public TMP_Text WristChecklistTextPublic => wristChecklistText;
        private Vector3 wristHomeLocalPos;
        private Quaternion wristHomeLocalRot;
        private bool wristHomeSaved;
        private Transform wristHomeParent;
        private int wristHomeSibling;
        private Transform wristRaiseRoot;
        private Vector3 wristHomeLocalScale;
        private GameObject vrWristToggleCanvas;
        private Button btnOpenWrist;
        private Button btnCloseWrist;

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
        private float evaOxygenPct = 99.6f;
        private float suitPressureKpa = 40.4f;
        private float heartRateBpm = 72f;
        private float breathPhase;
        private bool wasOutsideForO2;
        private bool tetherAlertLatched, n2AlertLatched, o2AlertLatched;
        private bool xrHelmetLaidOut;
        private EVAScreenFader screenFader;
        private EVADesktopPreviewController desktopPreview;
        private EVAAudioAtmosphere audioAtmosphere;
        private Renderer[] wristChips;
        private bool wristChipsCached;
        private string recentAlertMessage;
        private float recentAlertUntil;

        public float OxygenPct => evaOxygenPct;
        public float SuitPressureKpa => suitPressureKpa;
        public int HeartRateBpm => Mathf.RoundToInt(heartRateBpm);
        public float Exertion01 => Mathf.InverseLerp(72f, 112f, heartRateBpm);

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
            // Generous safe-zone breathing margin off viewport corners (no edge-hugging)
            var corner = hud.InverseTransformPoint(cam.ViewportToWorldPoint(new Vector3(.956f,.940f,depth)));
            float x = Mathf.Max(160f, corner.x - rightBox.rect.width * .5f);
            float y = corner.y - rightBox.rect.height * .5f;
            leftBox.anchoredPosition = new Vector2(-x, y);
            rightBox.anchoredPosition = new Vector2(x, y);
            if (helmetAlertBar != null && helmetAlertBar.transform is RectTransform alertRect)
            {
                var lower = hud.InverseTransformPoint(cam.ViewportToWorldPoint(new Vector3(.5f, .21f, depth)));
                alertRect.anchoredPosition = new Vector2(0f, lower.y);
            }
        }

        private void LayoutXRHelmetSafeZone()
        {
            if (xrHelmetLaidOut || !helmetHudCanvas) return;
            xrHelmetLaidOut = true;
            var hud = helmetHudCanvas.transform;
            // Move from eye-straining 0.28m to comfortable 1.22m stereo convergence depth in PICO VR
            hud.localPosition = new Vector3(0f, 0f, 1.22f);
            hud.localRotation = Quaternion.identity;
            hud.localScale = Vector3.one * 0.00136f;
            if (!leftBox) leftBox = hud.Find("HUD_LeftBox") as RectTransform;
            if (!rightBox) rightBox = hud.Find("HUD_RightBox") as RectTransform;
            // Keep strictly inside central 60% Fresnel sweet spot on PICO Neo 3
            if (leftBox) leftBox.anchoredPosition = new Vector2(-248f, 168f);
            if (rightBox) rightBox.anchoredPosition = new Vector2(248f, 168f);
            if (helmetAlertBar != null && helmetAlertBar.transform is RectTransform alertRect)
                alertRect.anchoredPosition = new Vector2(0f, -132f);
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
                LayoutXRHelmetSafeZone();
                EnsureVrWristControls();
                if (vrWristOpen)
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
                    FlightPanel.MakeVisorOverlay(t, 52, false);
                }
                // Keep the desktop readout inside the viewport, opposite the active controller.
                float margin = Mathf.Min(.285f,.154f*cam.aspect);
                t.position = cam.transform.position + cam.transform.forward * .56f + cam.transform.right * (desktopWristSide*margin) + cam.transform.up * .012f;
                t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
                t.localScale = wristHomeLocalScale * 1.48f;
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

        public void SetVrWristOpen(bool open)
        {
            if (DesktopMode)
            {
                SetWristRaised(open);
                return;
            }
            bool suitWorn = suitController != null && suitController.IsSuitWorn;
            vrWristOpen = open && suitWorn;
            wristRaised = vrWristOpen;
            RefreshAllUI();
        }

        public void RefreshWristControls()
        {
            EnsureVrWristControls();
            RefreshAllUI();
        }

        private void CloseWristMenu()
        {
            if (DesktopMode)
            {
                if (desktopPreview != null) desktopPreview.SetWristRaised(false);
                if (wristRaised) SetWristRaised(false);
            }
            else SetVrWristOpen(false);
        }

        private void EnsureVrWristControls()
        {
            if (wristHudCanvas == null) return;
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

            // 1. Ensure top-right Close button exists and is wired on EVA_WristHUD_Canvas.
            var bg = t.Find("Wrist_BG") as RectTransform;
            if (bg != null)
            {
                var closeTf = bg.Find("Btn_EVA_Close") as RectTransform;
                if (closeTf == null)
                {
                    var closeGo = new GameObject("Btn_EVA_Close", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                    closeGo.transform.SetParent(bg, false);
                    closeTf = closeGo.GetComponent<RectTransform>();
                    closeTf.anchorMin = closeTf.anchorMax = closeTf.pivot = Vector2.one * 0.5f;
                    closeTf.anchoredPosition = new Vector2(176f, 164f);
                    closeTf.sizeDelta = new Vector2(96f, 38f);
                    var cImg = closeGo.GetComponent<Image>();
                    cImg.color = new Color(0.16f, 0.24f, 0.34f, 0.96f);
                    var cBtn = closeGo.GetComponent<Button>();
                    cBtn.targetGraphic = cImg;
                    var lbl = OrbitView.Text(closeTf, "Label", "关闭", 0f, 0f, 88f, 34f, 20f, OrbitView.Paper, TextAlignmentOptions.Center);
                    lbl.fontStyle = FontStyles.Bold;
                }
                if (closeTf.TryGetComponent<Button>(out var closeBtn) && btnCloseWrist != closeBtn)
                {
                    btnCloseWrist = closeBtn;
                    btnCloseWrist.onClick.RemoveAllListeners();
                    btnCloseWrist.onClick.AddListener(CloseWristMenu);
                }
            }

            // 2. Ensure compact low-profile "腕表" toggle button exists on the left wrist for VR.
            if (vrWristToggleCanvas == null && wristHomeParent != null)
            {
                var existing = wristHomeParent.Find("EVA_WristToggle_Canvas");
                if (existing != null)
                {
                    vrWristToggleCanvas = existing.gameObject;
                    btnOpenWrist = existing.GetComponentInChildren<Button>(true);
                }
                else
                {
                    vrWristToggleCanvas = new GameObject("EVA_WristToggle_Canvas", typeof(RectTransform));
                    vrWristToggleCanvas.transform.SetParent(wristHomeParent, false);
                    var rt = vrWristToggleCanvas.GetComponent<RectTransform>();
                    rt.sizeDelta = new Vector2(164f, 72f);
                    rt.localPosition = new Vector3(0f, 0.045f, -0.01f);
                    rt.localRotation = wristHomeLocalRot;
                    rt.localScale = Vector3.one * 0.00034f;

                    var canvas = vrWristToggleCanvas.AddComponent<Canvas>();
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.worldCamera = Camera.main;
                    canvas.sortingOrder = 25;

                    var xrRc = vrWristToggleCanvas.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
                    xrRc.ignoreReversedGraphics = false;
                    var mouseRc = vrWristToggleCanvas.AddComponent<GraphicRaycaster>();
                    mouseRc.ignoreReversedGraphics = false;

                    var btnGo = new GameObject("Btn_EVA_OpenWrist", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                    btnGo.transform.SetParent(vrWristToggleCanvas.transform, false);
                    var brt = btnGo.GetComponent<RectTransform>();
                    brt.anchorMin = brt.anchorMax = brt.pivot = Vector2.one * 0.5f;
                    brt.anchoredPosition = Vector2.zero;
                    brt.sizeDelta = new Vector2(164f, 72f);

                    var img = btnGo.GetComponent<Image>();
                    img.color = new Color(0.025f, 0.065f, 0.115f, 0.94f);
                    btnOpenWrist = btnGo.GetComponent<Button>();
                    btnOpenWrist.targetGraphic = img;
                    var trim = FlightPanel.OpticalFrame(brt, "ToggleTrim", 0f, 0f, 164f, 72f, OrbitView.Ice, 0f, true, 10f);
                    trim.color = Color.clear;
                    trim.transform.SetAsFirstSibling();

                    var txt = OrbitView.Text(brt, "Label", "腕表", 0f, 0f, 146f, 56f, 28f, OrbitView.Paper, TextAlignmentOptions.Center);
                    txt.fontStyle = FontStyles.Bold;
                    vrWristToggleCanvas.SetActive(false);
                }

                if (btnOpenWrist != null)
                {
                    btnOpenWrist.onClick.RemoveAllListeners();
                    btnOpenWrist.onClick.AddListener(() => SetVrWristOpen(true));
                }
            }
        }

        public void SetWristRaised(bool raised)
        {
            bool desktop = DesktopMode;
            if(raised && !wristRaised && desktop)
            {
                // Choose the side once on raise to keep a live target stable under the mouse.
                desktopWristSide = 1f;
                var view = Camera.main;
                if(view && stage4 && stage4.ThermalGroupTransform)
                {
                    var panel=stage4.ThermalGroupTransform.position;
                    var uv=view.WorldToViewportPoint(panel);
                    if(uv.z>0 && uv.x>=.5f && (panel-view.transform.position).sqrMagnitude<4f)
                        desktopWristSide=-1f;
                }
            }
            wristRaised = raised;
            if (!desktop) vrWristOpen = raised && suitController != null && suitController.IsSuitWorn;
            if (wristHudCanvas != null)
            {
                bool show = desktop ? wristRaised : (suitController != null && suitController.IsSuitWorn && vrWristOpen);
                if (wristHudCanvas.activeSelf != show) wristHudCanvas.SetActive(show);
            }
            if (desktop) SetWristChips(wristRaised);
            RefreshAllUI();
        }

        private void Awake()
        {
            if (wristHudCanvas != null)
            {
                var xrRaycaster = wristHudCanvas.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
                if (xrRaycaster != null) xrRaycaster.ignoreReversedGraphics = true;
            }
            WireWristButtons();
            EnsureConsoleTitle();
            audioAtmosphere = GetComponent<EVAAudioAtmosphere>();
            if (!audioAtmosphere) audioAtmosphere = FindObjectOfType<EVAAudioAtmosphere>();
            RefreshAllUI();
        }

        public void ResetTelemetry()
        {
            evaOxygenPct = 99.6f;
            suitPressureKpa = 40.4f;
            heartRateBpm = 72f;
            breathPhase = 0f;
            wasOutsideForO2 = false;
            tetherAlertLatched = n2AlertLatched = o2AlertLatched = false;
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
            if (StarPatrol.UI.StationMissionManager.Instance != null)
                StarPatrol.UI.StationMissionManager.Instance.OnMissionResetEvent.AddListener(ResetTelemetry);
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
            if (StarPatrol.UI.StationMissionManager.Instance != null)
                StarPatrol.UI.StationMissionManager.Instance.OnMissionResetEvent.RemoveListener(ResetTelemetry);
        }

        private void Update()
        {
            UpdatePhysiology();
            refreshTimer += Time.unscaledDeltaTime;
            if (refreshTimer >= 0.12f)
            {
                refreshTimer = 0f;
                RefreshAllUI();
            }
        }

        private void UpdatePhysiology()
        {
            bool suitWorn = suitController != null && suitController.IsSuitWorn;
            bool helmetOn = suitController != null && suitController.IsHelmetOn;
            bool outside = airlockSequence != null && airlockSequence.IsOutside;
            float kpa = airlockSequence != null ? airlockSequence.AirlockPressureKpa : 101.3f;

            if (!outside && wasOutsideForO2 && (!suitWorn || (airlockSequence != null && airlockSequence.CurrentState == EVAAirlockState.PressurizedIndoors)))
            {
                evaOxygenPct = 99.6f;
                wasOutsideForO2 = false;
            }

            // Strictly freeze simulation while paused or menu-blocked (B3-01).
            float dt = OrbitMenu.Blocked ? 0f : Mathf.Min(0.05f, Time.deltaTime);
            if (dt <= 0f) return;

            bool thrusting = outside && spaceLocomotion != null && spaceLocomotion.IsThrusting;
            bool climbing = outside && spaceLocomotion != null && spaceLocomotion.IsActivelyClimbing;
            bool tetherWarn = outside && safetyTether != null && safetyTether.IsWarning;
            bool tetherClamp = outside && safetyTether != null && safetyTether.IsClamped;
            bool lowN2 = outside && spaceLocomotion != null && spaceLocomotion.IsNitrogenLow;

            if (outside)
            {
                wasOutsideForO2 = true;
                var mission = StarPatrol.UI.StationMissionManager.Instance;
                bool guided = mission != null && mission.Shift.Guided;
                // Action-coupled oxygen drain: idle (including jetpack ON without thrust) < climbing < active thrust.
                float drainPerSec = thrusting ? 0.095f : climbing ? 0.070f : 0.032f;
                evaOxygenPct = Mathf.Max(guided ? 20f : 12f, evaOxygenPct - drainPerSec * dt);
            }

            // B3-03: continuous heart-rate model with natural buildup and recovery.
            float targetBpm = 72f;
            if (!outside)
            {
                targetBpm = kpa < 100.5f ? Mathf.Lerp(72f, 82f, Mathf.Clamp01(1f - kpa / 101.3f)) : 72f;
            }
            else
            {
                targetBpm = 80f;
                if (climbing) targetBpm = Mathf.Max(targetBpm, 96f);
                if (thrusting) targetBpm = Mathf.Max(targetBpm, 102f);
                if (tetherWarn) targetBpm = Mathf.Max(targetBpm, tetherClamp ? 114f : 108f);
                if (lowN2 || evaOxygenPct < 35f) targetBpm += 5f;
            }
            float hrRate = targetBpm > heartRateBpm ? 0.85f : 0.42f;
            heartRateBpm = Mathf.Lerp(heartRateBpm, targetBpm, 1f - Mathf.Exp(-hrRate * dt));

            // B3-02: continuous suit internal pressure across pressurized -> depressurize -> vacuum -> repressurize.
            float vac = outside ? 1f : Mathf.Clamp01(1f - kpa / 101.3f);
            float exertion = Mathf.InverseLerp(72f, 112f, heartRateBpm);
            breathPhase += dt * Mathf.Lerp(1.55f, 2.35f, exertion);
            float targetSuitKpa = Mathf.Lerp(40.4f, 39.8f, vac) + Mathf.Sin(breathPhase) * 0.14f;
            suitPressureKpa = Mathf.MoveTowards(suitPressureKpa, targetSuitKpa, dt * 1.15f);

            // B3-03: couple breathing audio to exertion & duck automatically for FlightControlVoice.
            if (helmetOn)
            {
                if (!audioAtmosphere) audioAtmosphere = FindObjectOfType<EVAAudioAtmosphere>();
                bool voiceBusy = FlightControlVoice.Instance != null && FlightControlVoice.Instance.Busy;
                audioAtmosphere?.SetExertion(exertion, voiceBusy);
            }

            // B3-04: friendly edge-triggered warning accounting with hysteresis (never hard-fails or blocks return).
            if (!outside)
            {
                tetherAlertLatched = n2AlertLatched = o2AlertLatched = false;
            }
            else
            {
                if (tetherClamp) tetherAlertLatched = true;
                else if (safetyTether == null || safetyTether.CurrentDistance < safetyTether.MaxTetherLength - 1.2f)
                    tetherAlertLatched = false;

                if (lowN2) n2AlertLatched = true;
                else if (spaceLocomotion == null || spaceLocomotion.NitrogenPct > 30f)
                    n2AlertLatched = false;

                if (evaOxygenPct < 35f) o2AlertLatched = true;
                else if (evaOxygenPct > 40f) o2AlertLatched = false;
            }
            var activeMission = StarPatrol.UI.StationMissionManager.Instance;
            if (activeMission != null && activeMission.Shift.Running && !activeMission.Shift.Guided)
            {
                activeMission.Shift.SetSafetyAlert(OrbitShift.AlertTether, tetherAlertLatched, "安全绳触限告警");
                activeMission.Shift.SetSafetyAlert(OrbitShift.AlertNitrogen, n2AlertLatched, "冷气氮气低余量");
                activeMission.Shift.SetSafetyAlert(OrbitShift.AlertOxygen, o2AlertLatched, "舱外氧量偏低");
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
                btnReelBack.onClick.AddListener(() =>
                {
                    if (!DesktopMode) SetVrWristOpen(false);
                    safetyTether?.ReelBackToAirlock();
                });
            }
            if (btnReturnAirlock != null)
            {
                btnReturnAirlock.onClick.RemoveAllListeners();
                btnReturnAirlock.onClick.AddListener(() =>
                {
                    if (!DesktopMode) SetVrWristOpen(false);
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
            EnsureVrWristControls();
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
            if (!suitController || !suitController.IsSuitWorn)
            {
                vrWristOpen = false;
                if (!DesktopMode) wristRaised = false;
            }
            RefreshAllUI();
        }

        private void OnAirlockChanged(EVAAirlockState state)
        {
            if (state == EVAAirlockState.Transitioning) StowDesktopWrist();
            if (state == EVAAirlockState.Transitioning || state == EVAAirlockState.OutsideEVA || state == EVAAirlockState.PressurizedIndoors)
            {
                vrWristOpen = false;
                if (!DesktopMode) wristRaised = false;
            }
            if (state == EVAAirlockState.PressurizedIndoors && wasOutsideForO2)
            {
                evaOxygenPct = 99.6f;
                wasOutsideForO2 = false;
                tetherAlertLatched = n2AlertLatched = o2AlertLatched = false;
            }
            RefreshAllUI();
        }
        private void OnBannerChanged(string message, bool alert)
        {
            if (alert && !string.IsNullOrEmpty(message))
            {
                recentAlertMessage = message;
                recentAlertUntil = Time.unscaledTime + 2.8f;
            }
            else if (!alert)
            {
                recentAlertMessage = null;
                recentAlertUntil = 0f;
            }
            RefreshAllUI();
        }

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
                EnsureVrWristControls();
                // Desktop play: wrist tablet appears while raised (V).
                // VR play: default collapsed to a compact left-wrist "腕表" chip so it
                // never blocks FOV; user opens it via the chip and closes via "关闭".
                bool desktop = DesktopMode;
                bool suppressVr = !desktop && (OrbitMenu.Blocked || OrbitTraverse.HasControl ||
                    (airlockSequence && (airlockSequence.CurrentState == EVAAirlockState.Transitioning || airlockSequence.ReturningToPort)) ||
                    (safetyTether && safetyTether.IsReeling));
                if (suppressVr && vrWristOpen)
                {
                    vrWristOpen = false;
                    wristRaised = false;
                }
                if (!suitWorn && vrWristOpen)
                {
                    vrWristOpen = false;
                    wristRaised = false;
                }
                bool showWrist = suitWorn && (desktop ? wristRaised : vrWristOpen);
                if (wristHudCanvas.activeSelf != showWrist) wristHudCanvas.SetActive(showWrist);
                if (vrWristToggleCanvas != null)
                {
                    bool showToggle = suitWorn && !desktop && !vrWristOpen && !suppressVr;
                    if (vrWristToggleCanvas.activeSelf != showToggle) vrWristToggleCanvas.SetActive(showToggle);
                }
                // The desktop pose is supplied by LateUpdate. Its detached
                // canvas must not re-enable XR controller objects or their inputs.
                if (desktop) SetWristChips(wristRaised && suitWorn);
            }

            if (screenFader == null) screenFader = FindObjectOfType<EVAScreenFader>();
            if (screenFader != null)
                screenFader.SetHelmetVisor(helmetOn, helmetOn && suitController != null && suitController.IsGoldVisorDown);

            float nitrogenPct = spaceLocomotion != null ? spaceLocomotion.NitrogenPct : 100f;

            if (helmetOn)
            {
                int bpm = Mathf.RoundToInt(heartRateBpm + Mathf.Sin(breathPhase * 0.65f) * 1.6f);
                if (instrument!=null)
                {
                    instrument.Read(outside,safetyTether,kpa,suitController.IsGoldVisorDown,bpm,evaOxygenPct,suitPressureKpa,nitrogenPct);
                }
                else if (helmetLeftStatsText != null)
                {
                    helmetLeftStatsText.text =
                        $"氧量 {evaOxygenPct:F1}%\n服内压 {suitPressureKpa:F1} kPa\n心率 {bpm} bpm";
                }
                if (instrument==null && helmetRightStatsText != null)
                {
                    string extTemp = outside ? "舱外  /  真空" : "气温  22°C";
                    string visorStr = suitController.IsGoldVisorDown ? "滤光已开" : "滤光已关";
                    string tetherStr = (outside && safetyTether != null)
                        ? $"安全绳 {safetyTether.CurrentDistance:F1}m · 氮气 {Mathf.RoundToInt(nitrogenPct)}%"
                        : $"气闸压 {kpa:F1} kPa";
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
                            if(traverse.NearDockRail) action="左键点机械臂停靠";
                            else if(traverse.AtDockPanel) action="点击锁止，保持 1 秒";
                        }
                        helmetAlertText.text = $"绳长告警   {safetyTether.CurrentDistance:F1} m     "+action;
                    }
                    else if (outside && spaceLocomotion != null && spaceLocomotion.IsNitrogenDepleted)
                    {
                        helmetAlertText.color = OrbitView.Coral;
                        helmetAlertText.text = $"氮气耗尽 · 就近抓 {spaceLocomotion.NearestHandrailLabel()} 或收绳返舱";
                    }
                    else if (outside && spaceLocomotion != null && spaceLocomotion.IsNitrogenLow)
                    {
                        helmetAlertText.color = OrbitView.Gold;
                        helmetAlertText.text = $"氮气偏低 {Mathf.RoundToInt(nitrogenPct)}% · 建议就近抓 {spaceLocomotion.NearestHandrailLabel()}";
                    }
                    else if (outside && evaOxygenPct < 35f)
                    {
                        helmetAlertText.color = OrbitView.Gold;
                        helmetAlertText.text = $"氧量偏低 {evaOxygenPct:F1}% · 请留意气闸返舱";
                    }
                    else if (!outside && !string.IsNullOrEmpty(recentAlertMessage) && Time.unscaledTime < recentAlertUntil)
                    {
                        helmetAlertText.color = OrbitView.Gold;
                        helmetAlertText.text = recentAlertMessage;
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
                string jet = (spaceLocomotion != null && spaceLocomotion.IsNitrogenDepleted) ? "耗尽" :
                    (spaceLocomotion != null && spaceLocomotion.IsJetpackEnabled) ? "开" : "关";
                int done = inspectController != null ? inspectController.CompletedCount : 0;
                wristChecklistText.text =
                    $"<color=#96C8D6>巡检 {done}/3   喷气 {jet}   氮气 {Mathf.RoundToInt(nitrogenPct)}%</color>\n"+
                    $"01   机械臂脚限位<pos=57%>{Mark(d0,c0)}\n"+
                    $"02   太阳翼主路<pos=57%>{Mark(d1,c1)}\n"+
                    $"03   散热器百叶<pos=57%>{Mark(d2,c2)}";
                bool occupied = roboticArmRide && roboticArmRide.IsRiding;
                bool busy = safetyTether && safetyTether.IsReeling || airlockSequence && airlockSequence.ReturningToPort;
                if (btnReelBack) btnReelBack.interactable = outside && !busy && !occupied;
                if (btnToggleJetpack) btnToggleJetpack.interactable = outside && !busy && !occupied && !(spaceLocomotion && spaceLocomotion.IsNitrogenDepleted);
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
                bool showAlert = !string.IsNullOrEmpty(recentAlertMessage) && Time.unscaledTime < recentAlertUntil;
                string status = showAlert ? recentAlertMessage : airlockSequence.ConsoleStatus;
                consoleHintText.color = showAlert || status.StartsWith("缺少") || status.Contains("不出舱")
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


