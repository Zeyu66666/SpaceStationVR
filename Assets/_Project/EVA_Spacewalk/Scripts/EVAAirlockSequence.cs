using System;
using System.Collections;
using StarPatrol.UI;
using SpaceStationVR.Dawn;
using SpaceStationVR.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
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
        [Tooltip("工作人员模式：允许使用快速出舱演示，且演示不计入正式成绩")]
        [SerializeField] private bool staffMode = false;
        [SerializeField] private float depressurizeDuration = 3.5f;
        [SerializeField] private float repressurizeDuration = 2.8f;
        [SerializeField] private float fadeHalfDuration = 0.30f;
        [SerializeField] private Vector3 innerHatchOpenEulerOffset = new Vector3(0f, 110f, 0f);
        [SerializeField] private Vector3 outerCapOpenEulerOffset = new Vector3(0f, 110f, 0f);
        [SerializeField] private Color amberWarningColor = new Color(1.0f, 0.58f, 0.08f, 1f);

        private EVAAirlockState currentState = EVAAirlockState.PressurizedIndoors;
        private float airlockPressureKpa = 101.3f;
        private bool missionUnlocked = true;
        private StationMissionManager mission;
        public bool StaffMode => staffMode;
        public bool IsStaffDemo { get; private set; }
        public void SetStaffMode(bool on) { staffMode = on; }
        private string statusBanner = "气闸待命";
        private bool isAlertBanner;
        private Coroutine activeSequence;

        private TMP_Text cueSuit;
        private TMP_Text cueHelmet;
        private TMP_Text cueDepress;
        private TMP_Text cueRepress;
        private TMP_Text cueHatch;
        private TMP_Text cueQuick;
        private LineRenderer ringSuit;
        private LineRenderer ringHelmet;
        private LineRenderer ringDepress;
        private LineRenderer ringRepress;
        private LineRenderer ringHatch;
        private Bounds depressBounds;
        private Bounds repressBounds;
        private Renderer depressRenderer;
        private Renderer repressRenderer;
        private Material depressMat;
        private Material repressMat;
        private Color depressBaseColor;
        private Color repressBaseColor;
        private Color depressBaseEmission;
        private Color repressBaseEmission;
        private static readonly Vector3 CuePlayer = new Vector3(0f, -0.10f, 8.72f);
        private float cueRefreshTimer;
        private bool cuesBuilt;
        private static readonly Color CueActive = new Color(0.36f, 1f, 0.66f, 1f);
        private static readonly Color CueWarn = new Color(1f, 0.68f, 0.26f, 1f);
        private static readonly Color CueIdle = new Color(0.56f, 0.72f, 0.80f, 0.55f);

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

        public Transform InteriorReturnPoint => interiorReturnPoint;
        public Transform DepressurizeButtonTransform => depressurizeButton ? depressurizeButton.transform : null;
        public Transform ExitHatchTransform => innerHatchHinge ? innerHatchHinge : interiorReturnPoint;
        public string StatusBanner => statusBanner;
        public bool IsAlertBanner => isAlertBanner;

        /// <summary>控制台短状态：只说明当前可操作项或缺少的前置条件。</summary>
        public string ConsoleStatus
        {
            get
            {
                switch (currentState)
                {
                    case EVAAirlockState.Depressurizing:
                        return "泄压中";
                    case EVAAirlockState.DepressurizedIndoors:
                        return "真空 · 出舱口";
                    case EVAAirlockState.Transitioning:
                        return "出舱中";
                    case EVAAirlockState.OutsideEVA:
                        return "舱外 · 返舱口";
                    case EVAAirlockState.Repressurizing:
                        return "复压中";
                }

                if (suitController == null || !suitController.IsSuitWorn) return "缺少 舱外服";
                if (!suitController.IsHelmetOn) return "缺少 头盔";
                if (requireMainMissionForFormalEVA && !IsStaffDemo)
                {
                    if (mission == null) return "缺少 维修";
                    if (!mission.FullPatrol) return "短版演示 · 不出舱";
                    int left = Mathf.Max(0, 3 - mission.FixedCount);
                    if (left > 0) return "缺少 " + left + " 项维修";
                    if (!mission.WindowFullyOpen) return "缺少 穹顶开窗";
                    if (!missionUnlocked) return "缺少 穹顶开窗";
                }
                return "就绪 · 泄压后出舱";
            }
        }

        public bool FormalGateReady
        {
            get
            {
                if (!requireMainMissionForFormalEVA || IsStaffDemo) return true;
                return mission != null && mission.FullPatrol && mission.WindowFullyOpen && missionUnlocked;
            }
        }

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
            // 三个按钮相距约 18 cm，原始碰撞体却有 38 cm，会互相遮挡射线/手点。
            TuneButtonCollider(btnDepress, .08f);
            TuneButtonCollider(btnRepress, .08f);
            TuneButtonCollider(btnQuick, .08f);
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
            // 串行化引用来自合图时的 Bind；Awake 再收一次，保证运行期射线能分清三个按钮。
            TuneButtonCollider(depressurizeButton, .08f);
            TuneButtonCollider(repressurizeButton, .08f);
            TuneButtonCollider(quickEvaButton, .08f);
            ReachGate.EnsureOn(depressurizeButton);
            InstallAirlockReachGates();

            mission = FindObjectOfType<StationMissionManager>();
            if (gameObject.scene.name == "MainStation" && mission) requireMainMissionForFormalEVA = true;
            if (mission != null && requireMainMissionForFormalEVA)
            {
                // 正式出舱只看“遮板真正开完”，不看“三站修完”或“按下开窗”。
                missionUnlocked = false;
                mission.OnWindowOpenedEvent.AddListener(UnlockFormalEVA);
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

        private void Start()
        {
            SetBanner("气闸待命", false);
            BuildDeviceCues();
            RefreshDeviceCues();
        }

        private void Update()
        {
            if (!cuesBuilt) return;
            cueRefreshTimer += Time.unscaledDeltaTime;
            if (cueRefreshTimer < 0.2f) return;
            cueRefreshTimer = 0f;
            RefreshDeviceCues();
        }

        private void BuildDeviceCues()
        {
            if (cuesBuilt) return;
            var root = new GameObject("EVA_DeviceCues").transform;
            root.SetParent(transform, false);
            Vector3 player = new Vector3(0f, -0.10f, 8.72f);

            var suitGo = FindSceneObject("EVA_Suit_Display");
            var helmetGo = FindSceneObject("EVA_Helmet_Prop");
            Vector3 suitPos = suitGo ? suitGo.transform.position : new Vector3(1.20f, -0.62f, 7.42f);
            Vector3 helmetPos = helmetGo ? helmetGo.transform.position : new Vector3(1.20f, 0.38f, 7.44f);

            cueSuit = MakePlate(root, "EVA_Cue_Suit", new Vector3(0.55f, 0.15f, 7.85f), player,
                "舱外服", 50f, CueActive, 160f, 52f);
            cueHelmet = MakePlate(root, "EVA_Cue_Helmet", new Vector3(1.18f, 0.86f, 7.95f), player,
                "头盔", 46f, CueActive, 120f, 46f);

            var depressTf = depressurizeButton != null ? depressurizeButton.transform : null;
            var repressTf = repressurizeButton != null ? repressurizeButton.transform : null;
            var quickTf = quickEvaButton != null ? quickEvaButton.transform : null;
            Bounds dB = depressTf != null ? ButtonBounds(depressTf) : new Bounds(new Vector3(-1.22f, -0.10f, 7.68f), Vector3.one * .16f);
            Bounds rB = repressTf != null ? ButtonBounds(repressTf) : new Bounds(new Vector3(-1.11f, -0.10f, 7.57f), Vector3.one * .16f);
            Bounds qB = quickTf != null ? ButtonBounds(quickTf) : new Bounds(new Vector3(-0.99f, -0.10f, 7.46f), Vector3.one * .16f);
            depressBounds = dB;
            repressBounds = rB;
            CacheButtonMaterial(depressTf, out depressRenderer, out depressMat, out depressBaseColor, out depressBaseEmission);
            CacheButtonMaterial(repressTf, out repressRenderer, out repressMat, out repressBaseColor, out repressBaseEmission);
            cueDepress = MakePlate(root, "EVA_Cue_Depress", dB.center + Vector3.up * 0.12f,
                player, "泄压", 38f, CueIdle, 96f, 38f);
            cueRepress = MakePlate(root, "EVA_Cue_Repress", rB.center + Vector3.up * 0.12f,
                player, "复压", 38f, CueIdle, 96f, 38f);
            cueQuick = MakePlate(root, "EVA_Cue_Quick", qB.center + Vector3.up * (qB.extents.y + 0.07f),
                player, "演示", 34f, CueIdle, 86f, 34f);

            Vector3 ladderPos = FindLadderCenter();
            cueHatch = MakePlate(root, "EVA_Cue_Hatch",
                ladderPos + new Vector3(0f, -0.12f, 0.34f), player,
                "出舱口", 48f, CueIdle, 170f, 50f);

            ringSuit = MakeRing(root, "EVA_Cue_SuitRing", new Vector3(1.20f, 0.02f, 7.42f),
                player - new Vector3(1.20f, 0.02f, 7.42f), 0.28f, CueActive);
            ringHelmet = MakeRing(root, "EVA_Cue_HelmetRing", new Vector3(1.20f, 0.45f, 7.44f),
                player - new Vector3(1.20f, 0.45f, 7.44f), 0.25f, CueActive);
            ringDepress = MakeRing(root, "EVA_Cue_ActionRing",
                (depressurizeButton != null ? depressurizeButton.transform.position : new Vector3(-1.22f, -0.14f, 7.68f)) + Vector3.up * 0.03f,
                CuePlayer - ((depressurizeButton != null ? depressurizeButton.transform.position : new Vector3(-1.22f, -0.14f, 7.68f)) + Vector3.up * 0.03f),
                0.095f, CueActive);
            ringRepress = null;
            ringHatch = MakeRing(root, "EVA_Cue_HatchRing", ladderPos,
                player - ladderPos, 0.38f, CueActive);

            // 出舱口方向：两枚朝上的箭头，只在真空就绪时点亮，贴在爬梯上方。
            MakeChevron(root, "EVA_Cue_ExitArrowA", ladderPos + new Vector3(0f, 0.28f, 0.12f), player, 0.06f, CueActive);
            MakeChevron(root, "EVA_Cue_ExitArrowB", ladderPos + new Vector3(0f, 0.42f, 0.12f), player, 0.06f, CueActive);

            // 出舱口本体也作为可点击面：玩家抬头看到亮起的舱口即可出舱，不必只靠细爬梯。
            var exitPoint = FindSceneObject("EVA_ExitHatch_Point");
            Vector3 hatchPos = exitPoint != null ? exitPoint.transform.position : new Vector3(0f, 1.35f, 8.55f);
            var exitGo = new GameObject("EVA_ExitControl");
            exitGo.transform.SetParent(root, false);
            exitGo.transform.position = hatchPos + new Vector3(0f, -0.05f, 0.10f);
            var exitBox = exitGo.AddComponent<BoxCollider>();
            exitBox.size = new Vector3(1.25f, 0.85f, 0.35f);
            exitBox.isTrigger = true;
            var exitSimple = exitGo.AddComponent<XRSimpleInteractable>();
            exitSimple.interactionManager = FindObjectOfType<XRInteractionManager>();
            exitSimple.colliders.Clear();
            exitSimple.colliders.Add(exitBox);
            exitSimple.activated.AddListener(_ => OnLadderExitRequested());
            exitSimple.selectEntered.AddListener(_ => OnLadderExitRequested());

            cuesBuilt = true;
            if (quickEvaButton != null) quickEvaButton.gameObject.SetActive(staffMode);
            if (cueQuick != null) cueQuick.gameObject.SetActive(staffMode);
        }

        private void RefreshDeviceCues()
        {
            bool worn = suitController != null && suitController.IsSuitWorn;
            bool helmet = suitController != null && suitController.IsHelmetOn;
            bool canDepress = currentState == EVAAirlockState.PressurizedIndoors && worn && helmet && FormalGateReady;
            bool canRepress = currentState == EVAAirlockState.OutsideEVA ||
                              currentState == EVAAirlockState.DepressurizedIndoors;
            bool canExit = currentState == EVAAirlockState.DepressurizedIndoors;

            if (cueSuit != null) cueSuit.gameObject.SetActive(!worn);
            if (ringSuit != null) ringSuit.enabled = !worn;
            if (cueHelmet != null) cueHelmet.gameObject.SetActive(worn && !helmet);
            if (ringHelmet != null) ringHelmet.enabled = worn && !helmet;

            SetCueColor(cueDepress, canDepress ? CueActive : CueIdle);
            SetCueColor(cueRepress, canRepress ? CueWarn : CueIdle);
            bool anyAction = canDepress || canRepress;
            if (ringDepress != null)
            {
                Vector3 ringCenter = (canDepress ? depressurizeButton.transform.position : repressurizeButton.transform.position)
                    + Vector3.up * 0.03f;
                SetRingShape(ringDepress, ringCenter, CuePlayer - ringCenter, 0.095f);
                SetRing(ringDepress, anyAction, canDepress ? CueActive : CueWarn);
            }
            SetCueColor(cueHatch, canExit ? CueActive : CueIdle);
            if (ringHatch != null) SetRing(ringHatch, canExit, CueActive);

            if (quickEvaButton != null)
            {
                bool showQuick = staffMode;
                if (quickEvaButton.gameObject.activeSelf != showQuick) quickEvaButton.gameObject.SetActive(showQuick);
                if (cueQuick != null) cueQuick.gameObject.SetActive(showQuick);
            }
        }

        private static void SetCueColor(TMP_Text label, Color color)
        {
            if (label != null) label.color = color;
        }

        private static void CacheButtonMaterial(Transform button, out Renderer renderer, out Material mat,
            out Color baseColor, out Color baseEmission)
        {
            renderer = button != null ? button.GetComponentInChildren<Renderer>() : null;
            mat = renderer != null ? renderer.material : null;
            baseColor = Color.white;
            baseEmission = Color.black;
            if (mat == null) return;
            if (mat.HasProperty("_BaseColor")) baseColor = mat.GetColor("_BaseColor");
            if (mat.HasProperty("_EmissionColor")) baseEmission = mat.GetColor("_EmissionColor");
        }

        private static void SetButtonGlow(Renderer renderer, Material mat, Color baseColor, Color baseEmission,
            bool on, Color color)
        {
            if (renderer == null || mat == null) return;
            mat.EnableKeyword("_EMISSION");
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", on ? Color.Lerp(baseColor, color, 0.80f) : baseColor);
            if (mat.HasProperty("_EmissionColor"))
                mat.SetColor("_EmissionColor", on ? color * 0.9f : baseEmission);
        }
        private static void SetRingShape(LineRenderer ring, Vector3 center, Vector3 normal, float radius)
        {
            if (ring == null) return;
            if (normal.sqrMagnitude < 1e-4f) normal = Vector3.forward;
            normal.Normalize();
            Vector3 u = Vector3.Cross(normal, Vector3.up);
            if (u.sqrMagnitude < 1e-4f) u = Vector3.right;
            u.Normalize();
            Vector3 v = Vector3.Cross(normal, u).normalized;
            for (int i = 0; i < ring.positionCount; i++)
            {
                float a = i / (float)ring.positionCount * Mathf.PI * 2f;
                ring.SetPosition(i, center + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * radius);
            }
        }
        private static void SetRing(LineRenderer ring, bool on, Color color)
        {
            if (ring == null) return;
            ring.enabled = on;
            if (!on) return;
            ring.startColor = color;
            ring.endColor = color;
            if (ring.sharedMaterial != null) ring.sharedMaterial.color = color;
        }

        private static TMP_Text MakePlate(Transform parent, string name, Vector3 pos, Vector3 lookAt,
            string text, float fontSize, Color color, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((pos - lookAt).normalized, Vector3.up));
            go.transform.localScale = Vector3.one * 0.0013f;

            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 16;
            canvas.worldCamera = Camera.main;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(width, height);

            var bg = new GameObject("BG", typeof(RectTransform)).AddComponent<Image>();
            bg.transform.SetParent(go.transform, false);
            bg.color = new Color(0.012f, 0.06f, 0.09f, 0.62f);
            bg.raycastTarget = false;
            ((RectTransform)bg.transform).sizeDelta = new Vector2(width, height);

            var textGo = new GameObject("Text", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var label = textGo.AddComponent<TextMeshProUGUI>();
            label.font = DawnFonts.Get();
            label.text = text;
            label.fontSize = fontSize;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.color = color;
            label.raycastTarget = false;
            ((RectTransform)textGo.transform).sizeDelta = new Vector2(width - 8f, height - 4f);
            return label;
        }

        private static LineRenderer MakeRing(Transform parent, string name, Vector3 center, Vector3 normal,
            float radius, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ring = go.AddComponent<LineRenderer>();
            ring.useWorldSpace = true;
            ring.loop = true;
            ring.positionCount = 40;
            ring.startWidth = ring.endWidth = 0.012f;
            ring.numCapVertices = 3;
            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.color = color;
            ring.sharedMaterial = mat;
            ring.startColor = ring.endColor = color;
            if (normal.sqrMagnitude < 1e-4f) normal = Vector3.forward;
            normal.Normalize();
            Vector3 u = Vector3.Cross(normal, Vector3.up);
            if (u.sqrMagnitude < 1e-4f) u = Vector3.right;
            u.Normalize();
            Vector3 v = Vector3.Cross(normal, u).normalized;
            for (int i = 0; i < 40; i++)
            {
                float a = i / 40f * Mathf.PI * 2f;
                ring.SetPosition(i, center + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * radius);
            }
            return ring;
        }

        private static Bounds ButtonBounds(Transform button)
        {
            var r = button.GetComponentInChildren<Renderer>();
            if (r != null) return r.bounds;
            return new Bounds(button.position, Vector3.one * .16f);
        }

        private static Vector3 FindLadderCenter()
        {
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>(true))
                if (r != null && r.name == "EVA_Airlock_Ladder") return r.bounds.center;
            return new Vector3(0f, 1.25f, 7.66f);
        }
        private static void MakeChevron(Transform parent, string name, Vector3 pos, Vector3 lookAt,
            float size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 3;
            line.startWidth = line.endWidth = 0.016f;
            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.color = color;
            line.sharedMaterial = mat;
            line.startColor = line.endColor = color;
            line.SetPosition(0, new Vector3(-size, size * 0.6f, 0f));
            line.SetPosition(1, new Vector3(0f, size, 0f));
            line.SetPosition(2, new Vector3(size, size * 0.6f, 0f));
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation((pos - lookAt).normalized, Vector3.up));
        }

        private static GameObject FindSceneObject(string name)
        {
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (t == null || t.name != name || !t.gameObject.scene.IsValid()) continue;
                return t.gameObject;
            }
            return null;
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

        private static void TuneButtonCollider(XRBaseInteractable button, float worldSize)
        {
            if (!button) return;
            foreach (var col in button.GetComponentsInChildren<Collider>(true))
            {
                if (!col) continue;
                var scale = col.transform.lossyScale;
                float unit = Mathf.Max(.001f, Mathf.Min(Mathf.Abs(scale.x), Mathf.Min(Mathf.Abs(scale.y), Mathf.Abs(scale.z))));
                if (col is BoxCollider box) box.size = Vector3.one * (worldSize / unit);
                else if (col is SphereCollider sphere) sphere.radius = worldSize * .5f / unit;
                else if (col is CapsuleCollider capsule) { capsule.radius = worldSize * .5f / unit; capsule.height = worldSize / unit; }
                Debug.Log("[EVAAirlock] 按钮碰撞体 " + button.name + " -> " + col.GetType().Name + " @" + worldSize + "m");
            }
        }

        private void UnlockFormalEVA()
        {
            if (requireMainMissionForFormalEVA &&
                (mission == null || !mission.FullPatrol || !mission.WindowFullyOpen)) return;
            missionUnlocked = true;
            SetBanner("气闸已解锁", alert: false);
        }

        private void DenyFormalEVA(string reason, string voiceId)
        {
            SetBanner(reason, alert: true);
            // 驳回只保留横幅与警示音，不再用语音重复简单错误。
            SpaceStationVR.Dawn.DawnAudio.PlayAt("warn", transform.position, .4f);
            Debug.LogWarning("[EVAAirlock] 正式出舱被阻断：" + reason);
        }

        private void OnMissionReset()
        {
            if (requireMainMissionForFormalEVA) missionUnlocked = false;
            IsStaffDemo = false;
            StopAllCoroutines();
            activeSequence = null;
            // 复位必须卸下服装与头盔，避免下一局带着上一局的穿戴状态。
            suitController?.UnequipAll();
            roboticArmRide?.StopTour(true);
            safetyTether?.CancelReel();
            safetyTether?.SetTetherActive(false);
            spaceLocomotion?.SetExteriorActive(false);
            inspectController?.SetInspectionActive(false);
            inspectController?.ResetAllCheckpoints();
            if (spaceStationExterior) spaceStationExterior.SetActive(false);
            if (spaceStationInterior) spaceStationInterior.SetActive(true);
            if (currentState != EVAAirlockState.PressurizedIndoors && playerRig && interiorReturnPoint)
                playerRig.SetPositionAndRotation(interiorReturnPoint.position,interiorReturnPoint.rotation);
            if (innerHatchHinge) innerHatchHinge.localRotation = innerHatchClosedRot;
            if (outerCapHinge) outerCapHinge.localRotation = outerCapClosedRot;
            if (nodeLightCaptured && nodeHubLight)
            {
                nodeHubLight.color = cachedNodeLightColor;
                nodeHubLight.intensity = cachedNodeLightIntensity;
            }
            airlockPressureKpa = 101.3f;
            audioAtmosphere?.RestoreAllCabinAudio();
            screenFader?.SetFadeImmediate(0);
            if (suitController && suitController.IsSuitWorn) suitController.UnequipAll();
            SetState(EVAAirlockState.PressurizedIndoors);
            SetBanner("缺少 维修",false);
        }

        private void OnDepressurizePressed(ActivateEventArgs args)
        {
            if (!ReachAllows(args.interactorObject, depressurizeButton)) return;
            TryStartDepressurize();
        }

        private void OnDepressurizeSelected(SelectEnterEventArgs args)
        {
            if (!ReachAllows(args.interactorObject, depressurizeButton)) return;
            TryStartDepressurize();
        }

        bool ReachAllows(IXRInteractor interactor, XRBaseInteractable target)
        {
            if (interactor == null || target == null) return true; // 桌面直接调用由桌面触及守卫负责
            var col = target.GetComponentInChildren<Collider>();
            if (col == null) return true;
            bool ok = interactor is XRRayInteractor ray
                ? PhysicalReach.RayCanReach(ray.transform, col) && !PhysicalReach.BlockedByWall(ray.transform, col)
                : PhysicalReach.HandCanReach(interactor.transform, col);
            if (!ok) return false;
            return ok;
        }

        void InstallAirlockReachGates()
        {
            foreach (var name in new[] { "EVA_Suit_Equip_Trigger", "EVA_Suit_Display", "EVA_Helmet_Grab_Attach", "EVA_Helmet_Prop" })
                foreach (var t in FindObjectsOfType<Transform>(true))
                    if (t.name == name)
                        foreach (var i in t.GetComponentsInChildren<XRBaseInteractable>(true))
                            ReachGate.EnsureOn(i);
        }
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
                SetBanner("缺少 泄压", alert: true);
            }
        }

        private Func<bool> normalReturnGate;
        public void SetNormalReturnGate(Func<bool> gate) => normalReturnGate = gate;
        public bool RequestNormalReturn()
        {
            if (normalReturnGate != null && !normalReturnGate()) return false;
            return TryReturnAndRepressurize();
        }

        private void OnExteriorReturnRequested()
        {
            if (normalReturnGate != null && !normalReturnGate()) return;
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
                SetBanner("缺少 头盔", alert: true);
                audioAtmosphere?.PlayBoneConductionTap(null, 0.55f, 0.22f);
                Debug.LogWarning("[EVAAirlock] 阻断泄压：缺少 头盔。");
                return false;
            }

            if (requireMainMissionForFormalEVA && !IsStaffDemo)
            {
                if (mission != null && !mission.FullPatrol)
                {
                    DenyFormalEVA("短版演示 · 不出舱", "eva_gate_short");
                    return false;
                }
                if (mission != null && !mission.WindowFullyOpen)
                {
                    DenyFormalEVA("缺少 穹顶开窗", "eva_gate_window");
                    return false;
                }
                if (!missionUnlocked)
                {
                    DenyFormalEVA("缺少 维修", "eva_gate_window");
                    return false;
                }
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
            if (requireMainMissionForFormalEVA && !staffMode)
            {
                DenyFormalEVA("快速出舱为工作人员专用", "eva_gate_staff");
                return;
            }
            IsStaffDemo = true;
            inspectController?.SetInspectionActive(false);
            SetBanner("工作人员演示 · 不计分", alert: false);
            activeSequence = StartCoroutine(QuickEVARoutine(depressSec, fadeHalfSec));
        }

        private IEnumerator QuickEVARoutine(float depressSec, float fadeHalfSec)
        {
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
            SetBanner("泄压中", alert: false);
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
            SetBanner("真空就绪 · 出舱口", alert: false);
            activeSequence = null;
            Debug.Log("[EVAAirlock] 泄压完成（0.0 kPa），天顶气闸已开启。");
        }

        private IEnumerator ExitToExteriorRoutine(float halfFade)
        {
            SetState(EVAAirlockState.Transitioning);
            SetBanner("出舱中", alert: false);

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
            SetBanner("舱外 · 系绳已连接", alert: false);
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
            SetBanner("复压中", alert: false);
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
            SetBanner("复压完成", alert: false);
            // 工作人员演示到此结束，后续正式出舱重新受闸门约束。
            IsStaffDemo = false;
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













