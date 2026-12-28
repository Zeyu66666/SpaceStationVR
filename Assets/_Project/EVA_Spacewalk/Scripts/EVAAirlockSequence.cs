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

        public const float ConsoleRayReach = 1.65f;
        public const float SuitRackRayReach = 1.45f;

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
        private XRSimpleInteractable wearHelmetControl;
        private XRSimpleInteractable exitControl;
        private float helmetNearHintUntil;
        private float exitNearHintUntil;
        private TMP_Text cueDepress;
        private TMP_Text cueRepress;
        private TMP_Text cueHatch;
        private TMP_Text cueQuick;
        private Renderer depressRenderer;
        private Renderer repressRenderer;
        private Material depressMat;
        private Material repressMat;
        private Color depressBaseColor;
        private Color repressBaseColor;
        private Color depressBaseEmission;
        private Color repressBaseEmission;
        private float cueRefreshTimer;
        private bool cuesBuilt;
        private static readonly Color CueActive = new Color(0.36f, 1f, 0.66f, 1f);
        private static readonly Color CueWarn = new Color(1f, 0.68f, 0.26f, 1f);
        private static readonly Color CueIdle = new Color(0.74f, 0.83f, 0.87f, 1f);

        private Quaternion innerHatchClosedRot;
        private Quaternion outerCapClosedRot;
        private bool hingesCaptured;
        private Color cachedNodeLightColor;
        private float cachedNodeLightIntensity;
        private bool nodeLightCaptured;

        public EVAAirlockState CurrentState => currentState;
        public float AirlockPressureKpa => airlockPressureKpa;
        public float HatchTravel { get; private set; }
        public bool IsOutside => currentState == EVAAirlockState.OutsideEVA;
        public bool IsMissionUnlocked => missionUnlocked;

        public Transform InteriorReturnPoint => interiorReturnPoint;
        public Transform DepressurizeButtonTransform => depressurizeButton ? depressurizeButton.transform : null;
        public Transform ExitHatchTransform => innerHatchHinge ? innerHatchHinge : interiorReturnPoint;
        public Transform HelmetWearControl => wearHelmetControl ? wearHelmetControl.transform : null;
        public Transform ExitCueControl => exitControl ? exitControl.transform : null;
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
            ReachGate.EnsureOn(depressurizeButton, ConsoleRayReach);
            ReachGate.EnsureOn(repressurizeButton, ConsoleRayReach);
            InstallAirlockReachGates();
            suitController?.SetJetpackSwitchInteractable(currentState == EVAAirlockState.OutsideEVA);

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

            // The two operations share one fixed badge on the rack. Blank surfaces are hidden with the text.
            var rack=new Vector3(1.10f,.687f,7.559f);
            var rackEye=rack+new Vector3(-1,0,1);
            cueSuit=MakePlate(root,"EVA_Cue_Suit",rack,rackEye,"穿舱外服",30,CueActive,339,79);
            cueHelmet=MakePlate(root,"EVA_Cue_Helmet",rack,rackEye,"戴头盔",30,CueActive,339,79);
            wearHelmetControl=MakeCueControl(root,cueHelmet,"EVA_HelmetWearControl",WearHelmetFromCue);
            FlightKey.Connect(wearHelmetControl.transform,cueHelmet.transform.parent,331,75);
            ReachGate.EnsureOn(wearHelmetControl);

            var depressTf = depressurizeButton != null ? depressurizeButton.transform : null;
            var repressTf = repressurizeButton != null ? repressurizeButton.transform : null;
            var quickTf = quickEvaButton != null ? quickEvaButton.transform : null;
            Bounds dB = depressTf != null ? ButtonBounds(depressTf) : new Bounds(new Vector3(-1.22f, -0.10f, 7.68f), Vector3.one * .16f);
            Bounds rB = repressTf != null ? ButtonBounds(repressTf) : new Bounds(new Vector3(-1.11f, -0.10f, 7.57f), Vector3.one * .16f);
            Bounds qB = quickTf != null ? ButtonBounds(quickTf) : new Bounds(new Vector3(-0.99f, -0.10f, 7.46f), Vector3.one * .16f);
            CacheButtonMaterial(depressTf, out depressRenderer, out depressMat, out depressBaseColor, out depressBaseEmission);
            CacheButtonMaterial(repressTf, out repressRenderer, out repressMat, out repressBaseColor, out repressBaseEmission);
            // Actual switch captions lie just above the keycaps and follow the orientation of the console.
            var up=new Vector3(1,.43f,1);
            Vector3 offset=new Vector3(.024f,.066f,.024f);
            cueDepress=MakePlate(root,"EVA_Cue_Depress",dB.center+offset,dB.center+offset+up,"泄压",25,CueIdle,118,52);
            cueRepress=MakePlate(root,"EVA_Cue_Repress",rB.center+offset,rB.center+offset+up,"复压",25,CueIdle,118,52);
            cueQuick=MakePlate(root,"EVA_Cue_Quick",qB.center+offset,qB.center+offset+up,"演示",25,CueIdle,118,52);
            Vector3 ladderPos=FindLadderCenter();
            cueHatch=MakePlate(root,"EVA_Cue_Hatch",ladderPos+new Vector3(0,-.22f,.23f),
                player,"出舱口",31,CueActive,312,90);
            // A ray points at the lit plate instead of an unseen volume at the hatch pivot.
            // Both controllers ignore trigger-only colliders; the movement hull uses layer 2 only.
            exitControl=MakeCueControl(root,cueHatch,"EVA_ExitControl",_=>OnLadderExitRequested());
            FlightKey.Connect(exitControl.transform,cueHatch.transform.parent,305,86);

            cuesBuilt = true;
            if (quickEvaButton != null) quickEvaButton.gameObject.SetActive(staffMode);
            if (cueQuick != null) cueQuick.transform.parent.gameObject.SetActive(staffMode);
        }

        private void RefreshDeviceCues()
        {
            bool worn = suitController != null && suitController.IsSuitWorn;
            bool helmet = suitController != null && suitController.IsHelmetOn;
            bool canDepress = currentState == EVAAirlockState.PressurizedIndoors && worn && helmet && FormalGateReady;
            bool canRepress = currentState == EVAAirlockState.OutsideEVA ||
                              currentState == EVAAirlockState.DepressurizedIndoors;
            bool canExit = currentState == EVAAirlockState.DepressurizedIndoors;

            bool inBay=currentState!=EVAAirlockState.OutsideEVA;
            if(cueSuit) cueSuit.transform.parent.gameObject.SetActive(inBay && !worn);
            if(cueHelmet)
            {
                bool canWear=inBay && worn && !helmet;
                cueHelmet.transform.parent.gameObject.SetActive(canWear);
                if(wearHelmetControl) wearHelmetControl.gameObject.SetActive(canWear);
                bool nearer=Time.unscaledTime<helmetNearHintUntil;
                cueHelmet.text=nearer?"靠近戴头盔":"戴头盔";
                SetCueColor(cueHelmet,nearer?CueWarn:CueActive);
            }
            if(cueHatch)
            {
                cueHatch.transform.parent.gameObject.SetActive(canExit);
                if(exitControl) exitControl.gameObject.SetActive(canExit);
                bool nearer=Time.unscaledTime<exitNearHintUntil;
                cueHatch.text=nearer?"请靠近梯架":"出舱口";
                SetCueColor(cueHatch,nearer?CueWarn:CueActive);
            }
            SetCueColor(cueDepress,canDepress?CueActive:CueIdle);
            SetCueColor(cueRepress,canRepress?CueWarn:CueIdle);
            if (quickEvaButton != null)
            {
                if (quickEvaButton.gameObject.activeSelf!=staffMode) quickEvaButton.gameObject.SetActive(staffMode);
                if(cueQuick) cueQuick.transform.parent.gameObject.SetActive(staffMode);
            }
        }

        private XRSimpleInteractable MakeCueControl(Transform root,TMP_Text caption,string name,Action<IXRInteractor> action)
        {
            var target=new GameObject(name);
            target.SetActive(false);
            target.transform.SetParent(root,false);
            var box=target.AddComponent<BoxCollider>();
            // Physical rays need a non-trigger. Small and fitted to the visible face.
            box.isTrigger=false;
            var simple=target.AddComponent<XRSimpleInteractable>();
            simple.interactionManager=FindObjectOfType<XRInteractionManager>();
            simple.colliders.Add(box);
            simple.activated.AddListener(e=>action(e.interactorObject));
            simple.selectEntered.AddListener(e=>action(e.interactorObject));
            AlignCueControl(simple,caption);
            return simple;
        }

        private static void AlignCueControl(XRSimpleInteractable control,TMP_Text caption)
        {
            if(!control || !caption || !(caption.transform.parent is RectTransform face)) return;
            var t=control.transform;
            var scale=face.lossyScale;
            t.SetPositionAndRotation(face.position-face.forward*.019f,face.rotation);
            t.GetComponent<BoxCollider>().size=new Vector3(
                face.rect.width*Mathf.Abs(scale.x)+.020f,face.rect.height*Mathf.Abs(scale.y)+.018f,.058f);
            // The collider has unit scale; it is not a child of the scaled world-space canvas.
        }

        internal void PlaceExitCue(Vector3 position,Quaternion rotation)
        {
            if(!cueHatch) return;
            cueHatch.transform.parent.SetPositionAndRotation(position,rotation);
            AlignCueControl(exitControl,cueHatch);
        }

        private void WearHelmetFromCue(IXRInteractor hand)
        {
            if(OrbitMenu.Blocked || !suitController || !suitController.IsSuitWorn ||
               suitController.IsHelmetOn || currentState!=EVAAirlockState.PressurizedIndoors) return;
            if(hand!=null)
            {
                var box=wearHelmetControl.GetComponent<Collider>();
                bool canReach=hand is XRRayInteractor
                    ? PhysicalReach.RayCanReach(hand.transform,box) && !PhysicalReach.BlockedByWall(hand.transform,box)
                    : PhysicalReach.HandCanReach(hand.transform,box);
                if(!canReach)
                {
                    helmetNearHintUntil=Time.unscaledTime+2.5f;
                    SetBanner("靠近整备架，再戴头盔",true);
                    RefreshDeviceCues();
                    return;
                }
            }
            suitController.EquipHelmet();
            RefreshDeviceCues();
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

            bool rack=width>130;
            go.transform.localScale=Vector3.one*(rack?.00126f:.00109f);
            FlightPanel.Panel(rt,"Mount",0,0,width,height,rack?FlightPanel.Case:FlightPanel.Well,rack?2.01f:2.8f);
            if(rack)
            {
                var symbol=name.EndsWith("Hatch")?FlightPanel.Symbol.Exit:name.EndsWith("Helmet")?FlightPanel.Symbol.Helmet:FlightPanel.Symbol.Suit;
                FlightPanel.Icon(rt,symbol,47-width*.5f,0,38,OrbitView.Ice);
            }
            return OrbitView.Text(rt,"Mark",text,rack?20:0,0,width-(rack?86:14),height-6,fontSize,
                rack?OrbitView.Paper:color,TextAlignmentOptions.Center);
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
            ReachGate.ReachBlockedTarget += OnReachBlockedTarget;
        }

        private void OnDisable()
        {
            ReachGate.ReachBlockedTarget -= OnReachBlockedTarget;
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
            approach = null;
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
            HatchTravel=0;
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

        private void OnDepressurizePressed(ActivateEventArgs args) => PressDepressurize(args.interactorObject);
        private void OnDepressurizeSelected(SelectEnterEventArgs args) => PressDepressurize(args.interactorObject);

        private void OnReachBlockedTarget(IXRSelectInteractable target, float distance)
        {
            if (OrbitMenu.Blocked || target == null) return;
            if (depressurizeButton != null && ReferenceEquals(target, depressurizeButton))
            {
                SetBanner("靠近泄压键，从正面操作", alert: true);
                SpaceStationVR.Dawn.DawnAudio.PlayAt("warn", depressurizeButton.transform.position, .35f);
                Debug.Log($"[EVAAirlock] 侧握泄压被 ReachGate 拦截：dist={distance:F2}m (max={ConsoleRayReach:F2}m) 或被舱壁遮挡。");
                return;
            }
            if (repressurizeButton != null && ReferenceEquals(target, repressurizeButton))
            {
                SetBanner("靠近复压键，从正面操作", alert: true);
                SpaceStationVR.Dawn.DawnAudio.PlayAt("warn", repressurizeButton.transform.position, .35f);
                Debug.Log($"[EVAAirlock] 侧握复压被 ReachGate 拦截：dist={distance:F2}m (max={ConsoleRayReach:F2}m) 或被舱壁遮挡。");
                return;
            }
            var tf = target.transform;
            if (tf && (tf.name == "EVA_Suit_Equip_Trigger" || tf.name == "EVA_Suit_Display" ||
                (tf.parent && tf.parent.name == "EVA_Suit_Display")))
            {
                SetBanner("靠近航天服展示架操作", alert: true);
                SpaceStationVR.Dawn.DawnAudio.PlayAt("warn", tf.position, .35f);
            }
        }

        void PressDepressurize(IXRInteractor source)
        {
            if (OrbitMenu.Blocked) return;
            if (!ReachAllows(source, depressurizeButton, ConsoleRayReach))
            {
                var col = depressurizeButton ? depressurizeButton.GetComponentInChildren<Collider>() : null;
                float dist = (source != null && col != null) ? PhysicalReach.DistanceTo(col, source.transform.position) : -1f;
                SetBanner("靠近泄压键，从正面操作", alert: true);
                SpaceStationVR.Dawn.DawnAudio.PlayAt("warn", depressurizeButton ? depressurizeButton.transform.position : transform.position, .35f);
                Debug.Log($"[EVAAirlock] 未泄压：射线超出触及范围或被舱壁遮挡 (dist={dist:F2}m, max={ConsoleRayReach:F2}m)。");
                return;
            }
            TryStartDepressurize();
        }

        bool ReachAllows(IXRInteractor interactor, XRBaseInteractable target, float maxRay = PhysicalReach.RayReach)
        {
            if (interactor == null || target == null) return true; // 桌面直接调用由桌面触及守卫负责
            var col = target.GetComponentInChildren<Collider>();
            if (col == null) return true;
            bool ok = interactor is XRRayInteractor ray
                ? PhysicalReach.CanReach(ray.transform, col, maxRay) && !PhysicalReach.BlockedByWall(ray.transform, col)
                : PhysicalReach.HandCanReach(interactor.transform, col);
            return ok;
        }

        void InstallAirlockReachGates()
        {
            foreach (var name in new[] { "EVA_Suit_Equip_Trigger", "EVA_Suit_Display" })
                foreach (var t in FindObjectsOfType<Transform>(true))
                    if (t.name == name)
                        foreach (var i in t.GetComponentsInChildren<XRBaseInteractable>(true))
                            ReachGate.EnsureOn(i, SuitRackRayReach);
            foreach (var name in new[] { "EVA_Helmet_Grab_Attach", "EVA_Helmet_Prop" })
                foreach (var t in FindObjectsOfType<Transform>(true))
                    if (t.name == name)
                        foreach (var i in t.GetComponentsInChildren<XRBaseInteractable>(true))
                            ReachGate.EnsureOn(i);
        }
        private void OnRepressurizePressed(ActivateEventArgs args) => PressRepressurize(args.interactorObject);
        private void OnRepressurizeSelected(SelectEnterEventArgs args) => PressRepressurize(args.interactorObject);

        void PressRepressurize(IXRInteractor source)
        {
            if (OrbitMenu.Blocked) return;
            if (!ReachAllows(source, repressurizeButton, ConsoleRayReach))
            {
                SetBanner("靠近复压键，从正面操作", alert: true);
                SpaceStationVR.Dawn.DawnAudio.PlayAt("warn", repressurizeButton ? repressurizeButton.transform.position : transform.position, .35f);
                return;
            }
            TryReturnAndRepressurize();
        }
        private void OnQuickEvaPressed(ActivateEventArgs _) => StartQuickEVADemo();
        private void OnQuickEvaSelected(SelectEnterEventArgs _) => StartQuickEVADemo();

        private void OnLadderExitRequested() => RequestLadder();

        // All player inputs share this gate. Do not start a straight-line climb
        // across a bulkhead if the player has floated back into the tunnel.
        public bool RequestLadder()
        {
            if (OrbitMenu.Blocked) return false;
            if (currentState == EVAAirlockState.PressurizedIndoors)
                SetBanner("请先完成气闸泄压", alert: true);
            if (currentState != EVAAirlockState.DepressurizedIndoors) return false;
            if (OrbitTraverse.Current && Camera.main)
            {
                var p = Camera.main.transform.position;
                var entry = OrbitAirlock.Rung(2);
                if (p.z < entry.z + .08f || Vector3.Distance(p, entry) > 2.14f)
                {
                    exitNearHintUntil=Time.unscaledTime+2.5f;
                    SetBanner("请移到梯架前，再握住横杆", alert: true);
                    RefreshDeviceCues();
                    return false;
                }
            }
            return TryExitToExterior();
        }

        private Func<bool> normalReturnGate;
        private Coroutine approach;
        public bool ReturningToPort => approach != null;
        EVAStage4Controller returnPanel;
        public bool ChoosingReturn => returnPanel && returnPanel.ReturnPromptOpen;
        public bool IsReturnChoice(Transform target) => ChoosingReturn &&
            (target == returnPanel.ReturnContinueControl || target == returnPanel.ReturnNowControl);
        public void SetNormalReturnGate(Func<bool> gate, EVAStage4Controller panel = null)
        {
            normalReturnGate = gate;
            returnPanel = panel;
        }
        public bool RequestNormalReturn()
        {
            if (!IsOutside || ReturningToPort || activeSequence != null || OrbitMenu.Blocked) return false;
            if (ChoosingReturn) return false;
            if (!IsStaffDemo && normalReturnGate != null && !normalReturnGate()) return false;
            return BeginConfirmedReturn();
        }

        // A confirmed early return and a completed patrol share the same route.
        // Keep the EVA state (including the suit and tether) until the hatch is reached.
        internal bool BeginConfirmedReturn()
        {
            if (!IsOutside || ReturningToPort || activeSequence != null || OrbitMenu.Blocked) return false;
            FindObjectOfType<EVAWristAndHelmetHUD>()?.StowDesktopWrist();
            if (IsStaffDemo || !OrbitTraverse.Current || !safetyTether || !safetyTether.IsTetherActive)
                return TryReturnAndRepressurize();
            if (!safetyTether.IsReeling && !(roboticArmRide && roboticArmRide.IsRiding)
                && safetyTether.AtPort) return TryReturnAndRepressurize();
            approach = StartCoroutine(ApproachPort());
            return true;
        }

        private IEnumerator ApproachPort()
        {
            SetBanner("返航中 · 正在靠近气闸", false);
            if (roboticArmRide && roboticArmRide.IsRiding) roboticArmRide.AbortTourAndReturn();
            yield return null;
            while (roboticArmRide && roboticArmRide.IsRiding && IsOutside) yield return null;
            if (IsOutside && safetyTether && !safetyTether.IsReeling)
                safetyTether.ReelBackToAirlock();
            while (safetyTether && safetyTether.IsReeling && IsOutside) yield return null;
            approach = null;
            if (!IsOutside) yield break;
            if (safetyTether && safetyTether.AtPort) TryReturnAndRepressurize();
            else SetBanner("返航中断 · 请重新收绳", true);
        }

        private void OnExteriorReturnRequested() => RequestNormalReturn();

        private void OnChestJetpackSwitch()
        {
            if (IsOutside && !ChoosingReturn && !ReturningToPort) spaceLocomotion?.ToggleJetpack();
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
                    DenyFormalEVA("先去穹顶开窗", "eva_gate_window");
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
            // The emergency path may pre-empt docking or reeling.
            if (approach != null) { StopCoroutine(approach); approach = null; }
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

            var traverse=SpaceStationVR.Dawn.OrbitTraverse.Current;
            if(traverse && !IsStaffDemo) yield return traverse.Climb();
            if(currentState!=EVAAirlockState.Transitioning) yield break;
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
                var traverse=SpaceStationVR.Dawn.OrbitTraverse.Current;
                bool retrace=traverse && !IsStaffDemo && interiorReturnPoint;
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
                        if(retrace) traverse.SeatForReturn();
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
                if(retrace && currentState==EVAAirlockState.Transitioning)
                    yield return traverse.Descend(interiorReturnPoint.position);
                if(currentState!=EVAAirlockState.Transitioning) yield break;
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

            float startTravel=HatchTravel;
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
                HatchTravel=Mathf.Lerp(startTravel,open?1:0,eased);
                if (innerHatchHinge != null) innerHatchHinge.localRotation = Quaternion.Slerp(innerStart, innerEnd, eased);
                if (outerCapHinge != null) outerCapHinge.localRotation = Quaternion.Slerp(outerStart, outerEnd, eased);
                yield return null;
            }

            HatchTravel=open?1:0;
            if (innerHatchHinge != null) innerHatchHinge.localRotation = innerEnd;
            if (outerCapHinge != null) outerCapHinge.localRotation = outerEnd;
        }

        private void SetState(EVAAirlockState next)
        {
            currentState = next;
            suitController?.SetJetpackSwitchInteractable(currentState == EVAAirlockState.OutsideEVA);
            if(cuesBuilt) RefreshDeviceCues();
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













