using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace StarPatrol.UI
{
    /// <summary>
    /// 全局任务状态机（成员 C）。三系统修复状态 / 应急照明→冷白光 / 计时 / 只开一次舷窗 / S·A 评级 / 整局重置。
    ///
    /// 舷窗实现要点（对应评审 P1）：
    ///  - 板件与 Closed/Open 标记全部是 [SerializeField]，随场景 / Prefab 实例一起保存，重开场景不会丢引用；
    ///  - 位移读的是 FBX 导入后的 Closed/Open 标记（每块板 2 个，共 4 个），不再用固定 Vector3.up 与估算位移；
    ///  - 收拢方向取标记连线在板件本地空间的主轴，即“导入后的竖直轴”，沿该轴缩到初始高度的 18%。
    ///
    /// 全场景只允许存在一个实例（单例入口 Instance），UI、三站、成员 D 的视听事件都接这一份。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationMissionManager : MonoBehaviour
    {
        public enum StationKind { Power = 0, LifeSupport = 1, BioLab = 2 }

        [System.Serializable]
        public class ShutterSetup
        {
            public string label = "Top";
            [Tooltip("板件本体：真实 FBX 里直接用 Window_Shutter_Top / _Bottom 整个节点")]
            public Transform board;
            [Tooltip("闭合标记（板件关闭时所在位置）")]
            public Transform closedMarker;
            [Tooltip("开启标记（收进导轨后的位置）")]
            public Transform openMarker;
            [HideInInspector] public Vector3 initialLocalScale = Vector3.one;
            [HideInInspector] public int collapseAxis = 1;
            [HideInInspector] public Vector3 closedWorld;
            [HideInInspector] public Vector3 openWorld;
        }

        [Header("唯一的任务状态机（场景里只能有一个）")]
        [Tooltip("留给成员 D / 三站脚本按名字取用；Awake 会自动填入场景中唯一的那个实例")]
        public string managerId = "StationMissionManager";

        [Header("灯光：开局应急照明 → 能源修复后冷白")]
        public List<Light> cabinLights = new List<Light>();
        public Color alarmColor = new Color(0.45f, 0.03f, 0.03f);
        public Color normalColor = new Color(0.86f, 0.92f, 1f);
        public float normalIntensity = 2.2f;
        [Tooltip("0 = 关闭警报闪烁")]
        [Range(0f, 1f)] public float alarmFlickerAmount = 0.35f;
        public float alarmFlickerSpeed = 5.5f;

        [Header("舷窗遮光板：读取 Closed/Open 标记，沿竖直轴收拢到初始高度 18%")]
        public ShutterSetup[] shutters = new ShutterSetup[0];
        [Range(0.05f, 0.5f)] public float shutterClosedHeightRatio = 0.18f;
        public float shutterDuration = 2.2f;
        [Tooltip("开窗前的前摇，等成员 D 的机械声起")]
        public float shutterDelay = 0.6f;
        public AnimationCurve shutterEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("评级：总耗时严格小于 120 秒才评 S")]
        public float sRankSeconds = 120f;

        [Header("面板")]
        public List<GameObject> sciencePanels = new List<GameObject>();
        [Tooltip("完整模式默认不自动开窗：由玩家抵近穹顶或主动操作触发")]
        public bool openWindowOnAllFixed = true;
        public GameObject resultPanel;
        public TMPro.TMP_Text resultSummaryText;

        [Header("额外复位目标：任何组件只要实现 ResetForNewRound() 拖进来即可")]
        public List<MonoBehaviour> customResetTargets = new List<MonoBehaviour>();

        [Header("调试")]
        public bool autoStartOnPlay = false;

        [Header("事件：供成员 D / UI 绑定")]
        public UnityEvent OnPowerFixedEvent = new UnityEvent();
        public UnityEvent OnLifeFixedEvent = new UnityEvent();
        public UnityEvent OnBioFixedEvent = new UnityEvent();
        public UnityEvent OnAllFixedEvent = new UnityEvent();
        public UnityEvent OnMissionResetEvent = new UnityEvent();
        public UnityEvent OnWindowOpenedEvent = new UnityEvent();

        /// <summary>场景中唯一的任务状态机实例</summary>
        public static StationMissionManager Instance { get; private set; }

        public bool IsPowerFixed => fixedStates[0];
        public bool IsLifeFixed => fixedStates[1];
        public bool IsBioFixed => fixedStates[2];
        public bool IsAllFixed => IsPowerFixed && IsLifeFixed && IsBioFixed;
        public bool IsMissionRunning { get; private set; }
        public bool IsMissionComplete { get; private set; }
        public bool IsWindowOpening => shutterRoutine != null;
        public bool WindowOpenedThisRun { get; private set; }
        /// <summary>遮板真正开完（不是按下开窗那一刻）。正式出舱只看这个。</summary>
        public bool WindowFullyOpen { get; private set; }
        public bool CanOpenWindow => IsAllFixed && IsMissionRunning && !WindowOpenedThisRun && shutterRoutine == null;
        public bool AutoOpenWindowInShort => true;
        public float ElapsedSeconds => elapsed;
        public float TotalTime { get; private set; }
        public int FixedCount => (IsPowerFixed ? 1 : 0) + (IsLifeFixed ? 1 : 0) + (IsBioFixed ? 1 : 0);

        /// <summary>按完成质量出报告，时间只记录不降级：短版三站恢复即 S；完整版按舱外核查点数。</summary>
        public string Grade => !FullPatrol ? "S" :
            CheckpointsCompleted >= 3 ? "S" : CheckpointsCompleted > 0 ? "A" : "B";
        public bool FullPatrol { get; private set; }
        public SpaceStationVR.Dawn.OrbitShift Shift { get; } = new SpaceStationVR.Dawn.OrbitShift();
        int nextShift;
        public int NextShift => nextShift % 3;
        public float IndoorTime { get; private set; }
        public float EvaTime { get; private set; }
        public int CheckpointsCompleted { get; private set; }
        public int CardsRead { get; private set; }
        public int Diagnosed { get; private set; }
        public bool IsDiagnosed(int i) => (Diagnosed & (1 << i)) != 0;
        public void Diagnose(int i)
        {
            if (FullPatrol && IsMissionRunning && !IsMissionComplete && i >= 0 && i < 3)
                Diagnosed |= 1 << i;
        }

        public enum StationStage { Fault = 0, Inserted = 1, Ready = 2, Online = 3 }
        readonly StationStage[] stages = new StationStage[3];
        public StationStage GetStage(int i) => i >= 0 && i < 3 ? stages[i] : StationStage.Fault;
        public void SetStage(int i, StationStage stage)
        {
            if (i < 0 || i >= 3 || stages[i] == stage) return;
            stages[i] = stage;
        }
        public void ReadCard() => CardsRead = Mathf.Min(3,CardsRead + 1);
        public void SetInspectionProgress(int count) => CheckpointsCompleted = Mathf.Clamp(count,0,3);
        public void FinishReturn(float outsideSeconds)
        {
            if (!FullPatrol || !IsAllFixed || !IsMissionRunning || IsMissionComplete) return;
            Shift.Stop();
            EvaTime = outsideSeconds;
            TotalTime = elapsed;
            IsMissionComplete = true;
            if (!IsWindowOpening) ShowResult();
        }

        public void StartFullPatrol()
        {
            if (IsMissionRunning) return;
            FullPatrol = true;
            StartMission();
        }

        readonly bool[] fixedStates = new bool[3];
        readonly List<LightSetup> lightSetups = new List<LightSetup>();
        float elapsed;
        bool resultShown;
        bool suppressEvents;
        Coroutine shutterRoutine;

        struct LightSetup
        {
            public Light light;
            public float baseIntensity;
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
                Debug.LogWarning("[C] 场景中出现多个 StationMissionManager：" + Instance.name + " / " + name +
                                 "。请只保留一个，否则 UI 与三站事件会接错实例。");
            Instance = this;

            CaptureLights();
            RebuildShuttersIfMissing();
            CaptureShutterInitial();
            ResetLights();
            RestoreShutters();
            HideEventPanels();
            if (autoStartOnPlay) StartCoroutine(StartMissionNextFrame());
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        IEnumerator StartMissionNextFrame()
        {
            yield return null;
            StartMission();
        }

        // ------------------------------------------------------------ 对外接口
        public void StartMission()
        {
            if (IsMissionRunning) return;
            Shift.Begin(FullPatrol ? nextShift++ : 0, !FullPatrol);
            IsMissionRunning = true;
            IsMissionComplete = false;
            resultShown = false;
            WindowOpenedThisRun = false;
            WindowFullyOpen = false;
            for (int i = 0; i < stages.Length; i++) stages[i] = StationStage.Fault;
            elapsed = 0f;
            TotalTime = 0f;
            for (int i = 0; i < fixedStates.Length; i++) fixedStates[i] = false;
            ResetLights();
            RestoreShutters();
            HideEventPanels();
            Debug.Log("[C] 巡检开始：应急照明模式");
        }

        public void CompletePowerRepair() => CompleteRepair((int)StationKind.Power);
        public void CompleteLifeRepair() => CompleteRepair((int)StationKind.LifeSupport);
        public void CompleteBioRepair() => CompleteRepair((int)StationKind.BioLab);

        /// <summary>整局重置：停协程 → 屏蔽事件 → 释放选择/复位三站与道具 → 灯光/舷窗/面板/计时复位</summary>
        public void RestartMission()
        {
            if (shutterRoutine != null) { StopCoroutine(shutterRoutine); shutterRoutine = null; }
            suppressEvents = true;
            Shift.Reset();
            FullPatrol = false;
            WindowOpenedThisRun = false;
            WindowFullyOpen = false;
            for (int i = 0; i < stages.Length; i++) stages[i] = StationStage.Fault;
            CardsRead = Diagnosed = CheckpointsCompleted = 0;
            IndoorTime = EvaTime = 0;
            IsMissionRunning = false;
            IsMissionComplete = false;
            resultShown = false;
            elapsed = 0f;
            TotalTime = 0f;
            for (int i = 0; i < fixedStates.Length; i++) fixedStates[i] = false;

            InvokeByConvention(CVars.ReleaseSelectionMethod);
            InvokeByConvention(CVars.ResetStationMethod);
            InvokeByConvention(CVars.ResetPropMethod);

            for (int i = 0; i < customResetTargets.Count; i++)
            {
                var mb = customResetTargets[i];
                if (mb != null) mb.SendMessage(CVars.ResetTargetMethod, SendMessageOptions.DontRequireReceiver);
            }

            ResetLights();
            RestoreShutters();
            HideEventPanels();
            OnMissionResetEvent?.Invoke();
            suppressEvents = false;
            Debug.Log("[C] 整局已重置（事件已屏蔽，避免复位期间误触发完成）");
        }

        // ------------------------------------------------------------ 舷窗（标记驱动）
        /// <summary>场景生成器 / 组长合图时调用：把板件与 Closed/Open 标记绑进序列化字段</summary>
        public void SetShutters(ShutterSetup top, ShutterSetup bottom)
        {
            shutters = new[] { top, bottom };
            CaptureShutterInitial();
            RestoreShutters();
        }

        /// <summary>字段为空时自动在场景里找回（Prefab 里的跨场景引用会被剥离，靠这里兜底）</summary>
        public void RebuildShuttersIfMissing()
        {
            bool missing = shutters == null || shutters.Length == 0;
            if (!missing)
            {
                for (int i = 0; i < shutters.Length; i++)
                    if (shutters[i] == null || shutters[i].board == null ||
                        shutters[i].closedMarker == null || shutters[i].openMarker == null)
                        missing = true;
            }
            if (!missing) return;

            var found = new List<ShutterSetup>();
            AddShutterIfFound(found, "Window_Shutter_Top", "top");
            AddShutterIfFound(found, "Window_Shutter_Bottom", "bottom");
            if (found.Count > 0) shutters = found.ToArray();
            else Debug.LogWarning("[C] 场景里找不到 Window_Shutter_Top / Window_Shutter_Bottom，舷窗开窗会被跳过");
        }

        /// <summary>
        /// 按真实 FBX 的结构绑定：板件 = Window_Shutter_Top/_Bottom 整个节点本身，
        /// 四个标记（..._Closed / ..._Open）与板件同级、直接挂在 SpaceStation_Root 下。
        /// 找法是“先同级、再全场景”，名称同时匹配 top/bottom 与 closed/open。
        /// </summary>
        void AddShutterIfFound(List<ShutterSetup> list, string boardName, string side)
        {
            var board = FindInScene(boardName);
            if (board == null)
            {
                // 名字可能带前后缀（FBX 导入成 _1 之类），退化为模糊匹配
                board = FindInScene(boardName, fuzzy: true);
            }
            if (board == null) return;

            var closed = ResolveMarker(board, "closed", side);
            var open = ResolveMarker(board, "open", side);

            if (closed == null || open == null)
            {
                Debug.LogWarning("[C] " + boardName + " 找不到 Closed/Open 标记（closed=" +
                                 (closed != null) + ", open=" + (open != null) + "）。可在 ⑥ 面板手动绑定。");
                return;
            }
            list.Add(new ShutterSetup { label = boardName, board = board, closedMarker = closed, openMarker = open });
        }

        /// <summary>
        /// 按名字找对象：用 Resources.FindObjectsOfTypeAll 而不是 GameObject.Find，
        /// 后者只找 **激活** 的对象，而 FBX 里的遮光板初始可能是关闭状态的（评审 P1 隐患）。
        /// </summary>
        static Transform FindInScene(string name, bool fuzzy = false)
        {
            string key = name.ToLowerInvariant();
            var all = Resources.FindObjectsOfTypeAll<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null) continue;
                if (t.gameObject.scene.IsValid() == false) continue;   // 排除 Prefab 资产本体
                string n = t.name.ToLowerInvariant();
                if (fuzzy ? n.Contains(key) : n == key) return t;
            }
            return null;
        }

        /// <summary>标记查找：同级优先，其次全场景；名字需同时含 kind(closed/open) 与 side(top/bottom)</summary>
        static Transform ResolveMarker(Transform board, string kind, string side)
        {
            if (board.parent != null)
            {
                var t = SearchMarkers(board.parent, kind, side, board, true);
                if (t != null) return t;
            }
            var root = board.root;
            if (root != null)
            {
                var t = SearchMarkers(root, kind, side, board, true);
                if (t != null) return t;
            }
            // 兼容旧结构：标记作为板件的子节点，名字就叫 Closed / Open
            return SearchMarkers(board, kind, null, board, false);
        }

        static Transform SearchMarkers(Transform scope, string kind, string side, Transform ignore, bool requireSide)
        {
            var all = scope.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                if (t == null || t == ignore || t == scope) continue;
                string n = t.name.ToLowerInvariant();
                if (!n.Contains(kind)) continue;
                if (requireSide && (side == null || !n.Contains(side))) continue;
                if (ignore != null && t.IsChildOf(ignore)) continue;   // 不要拿到板件内部的同名节点
                return t;
            }
            return null;
        }

        void CaptureShutterInitial()
        {
            if (shutters == null) return;
            for (int i = 0; i < shutters.Length; i++)
            {
                var s = shutters[i];
                if (s == null || s.board == null) continue;
                s.initialLocalScale = s.board.localScale;
                // 标记位置缓存成世界坐标：真实 FBX 里标记与板件同级、但父级不一定相同，
                // 用世界坐标可以避免“移动板件把标记一起带走”的反馈问题
                if (s.closedMarker != null) s.closedWorld = s.closedMarker.position;
                if (s.openMarker != null) s.openWorld = s.openMarker.position;
                s.collapseAxis = CollapseAxis(s);
            }
        }

        /// <summary>收拢轴：Closed→Open 的世界方向转到板件本地空间，取绝对值最大的分量（= 导入后的竖直轴）</summary>
        static int CollapseAxis(ShutterSetup s)
        {
            if (s.openMarker == null || s.closedMarker == null || s.board == null) return 1;
            Vector3 worldDir = s.openWorld - s.closedWorld;
            if (worldDir.sqrMagnitude < 1e-8f)
                worldDir = s.openMarker.position - s.closedMarker.position;
            if (worldDir.sqrMagnitude < 1e-8f) return 1;
            Vector3 dirLocal = s.board.InverseTransformDirection(worldDir.normalized);
            dirLocal.x = Mathf.Abs(dirLocal.x); dirLocal.y = Mathf.Abs(dirLocal.y); dirLocal.z = Mathf.Abs(dirLocal.z);
            if (dirLocal.x >= dirLocal.y && dirLocal.x >= dirLocal.z) return 0;
            return dirLocal.y >= dirLocal.z ? 1 : 2;
        }

        /// <summary>复位到 Closed 标记 + 原始高度</summary>
        public void RestoreShutters()
        {
            if (shutters == null) return;
            for (int i = 0; i < shutters.Length; i++)
            {
                var s = shutters[i];
                if (s == null || s.board == null) continue;
                s.board.position = ClosedWorld(s);

                Vector3 sc = s.initialLocalScale;
                if (sc == Vector3.zero) sc = s.board.localScale;
                s.board.localScale = sc;
            }
        }

        /// <summary>优先用 Awake 缓存的世界坐标，避免“板件是标记父级”时移动板件把标记带走</summary>
        static Vector3 ClosedWorld(ShutterSetup s)
        {
            if (s.closedWorld != Vector3.zero) return s.closedWorld;
            return s.closedMarker != null ? s.closedMarker.position : s.board.position;
        }

        static Vector3 OpenWorld(ShutterSetup s)
        {
            if (s.openWorld != Vector3.zero) return s.openWorld;
            return s.openMarker != null ? s.openMarker.position : s.board.position;
        }

        /// <summary>
        /// 0 = 全关（闭合标记处、100% 高度），1 = 全开（开启标记处、按实际 collapseAxis 收到 18%）。
        /// 抽成纯函数便于自检在编辑期验证，协程只负责推进 k。
        /// </summary>
        public void ApplyShutterProgress(float k)
        {
            if (shutters == null) return;
            k = Mathf.Clamp01(k);
            float ratio = Mathf.Lerp(1f, shutterClosedHeightRatio, k);
            for (int i = 0; i < shutters.Length; i++)
            {
                var s = shutters[i];
                if (s == null || s.board == null) continue;

                s.board.position = Vector3.Lerp(ClosedWorld(s), OpenWorld(s), k);

                Vector3 sc = s.initialLocalScale;
                if (sc == Vector3.zero) sc = Vector3.one;
                int axis = Mathf.Clamp(s.collapseAxis, 0, 2);
                sc[axis] *= ratio;
                s.board.localScale = sc;
            }
        }

        /// <summary>板件是否已到达开启标记（冒烟测试用来断言动画真的走完）</summary>
        public bool HasReachedOpenMarker(int index, float tolerance = 0.02f)
        {
            if (shutters == null || index < 0 || index >= shutters.Length) return false;
            var s = shutters[index];
            if (s == null || s.board == null) return false;
            Vector3 target = OpenWorld(s);
            float expected = s.initialLocalScale[Mathf.Clamp(s.collapseAxis, 0, 2)] * shutterClosedHeightRatio;
            float actual = s.board.localScale[Mathf.Clamp(s.collapseAxis, 0, 2)];
            return Vector3.Distance(s.board.position, target) <= tolerance &&
                   Mathf.Abs(actual - expected) <= 0.02f * Mathf.Max(0.01f, expected) + 0.005f;
        }

        IEnumerator OpenWindowRoutine()
        {
            if (shutterDelay > 0f) yield return new WaitForSeconds(shutterDelay);

            float t = 0f;
            while (t < shutterDuration)
            {
                t += Time.deltaTime;
                ApplyShutterProgress(shutterEase.Evaluate(Mathf.Clamp01(t / shutterDuration)));
                yield return null;
            }
            ApplyShutterProgress(1f);
            if (IsMissionComplete) ShowResult();
            shutterRoutine = null;
            WindowOpenedThisRun = true;
            WindowFullyOpen = true;
            OnWindowOpenedEvent?.Invoke();
        }

        /// <summary>整局只开一次窗；完整模式由抵近穹顶或主动操作调用。</summary>
        public bool TryOpenWindow()
        {
            if (!CanOpenWindow) return false;
            WindowOpenedThisRun = true;
            shutterRoutine = StartCoroutine(OpenWindowRoutine());
            Debug.Log("[C] 舷窗开启（本局首次）");
            return true;
        }

        // ------------------------------------------------------------ 状态机
        void CompleteRepair(int index)
        {
            if (suppressEvents || !IsMissionRunning)
            {
                Debug.LogWarning("[C] 未开赛或复位进行中，修复事件 " + index + " 被忽略");
                return;
            }
            if (fixedStates[index])
            {
                Debug.LogWarning("[C] 系统 " + index + " 本轮已修复，重复事件被忽略");
                return;
            }
            fixedStates[index] = true;
            stages[index] = StationStage.Online;

            switch ((StationKind)index)
            {
                case StationKind.Power:
                    // A cascade listener takes the bus synchronously, before any full-white frame.
                    OnPowerFixedEvent?.Invoke();
                    if (!busClaimed) SetCabinBus(1, 1, 1);
                    break;
                case StationKind.LifeSupport: OnLifeFixedEvent?.Invoke(); break;
                case StationKind.BioLab: OnBioFixedEvent?.Invoke(); break;
            }
            Debug.Log("[C] 修复完成：" + index + "，进度 " + FixedCount + "/3");

            if (IsAllFixed && !IsMissionComplete)
            {
                IndoorTime = elapsed;
                if (!FullPatrol)
                {
                    IsMissionComplete = true;
                    TotalTime = elapsed;
                    Shift.Stop();
                }
                OnAllFixedEvent?.Invoke();
                if (!FullPatrol || openWindowOnAllFixed) TryOpenWindow();
            }
        }

        void Update()
        {
            if (IsMissionRunning && !IsMissionComplete)
            {
                elapsed += Time.deltaTime;
                Shift.Advance(Time.deltaTime);
            }

            // The node hub may be owned by the EVA pressure sequence after recovery.
            if (!IsPowerFixed && alarmFlickerAmount > 0f)
            {
                float breath = 1f - .045f * alarmFlickerAmount * (1f - Mathf.Cos(Time.time * 1.8f));
                foreach (var s in lightSetups)
                    if (s.light) s.light.intensity = s.baseIntensity * EmergencyLevel * breath;
            }
        }

        void CaptureLights()
        {
            lightSetups.Clear();
            if (cabinLights != null && cabinLights.Count > 0)
            {
                for (int i = 0; i < cabinLights.Count; i++)
                {
                    var l = cabinLights[i];
                    if (l == null) continue;
                    lightSetups.Add(new LightSetup { light = l, baseIntensity = Mathf.Max(0.01f, l.intensity) });
                }
            }
            else
            {
                foreach (var l in FindObjectsOfType<Light>())
                {
                    if (l == null || l.type == LightType.Directional) continue;
                    lightSetups.Add(new LightSetup { light = l, baseIntensity = Mathf.Max(0.01f, l.intensity) });
                }
            }
        }

        const float EmergencyLevel = .20f;
        bool busClaimed;
        Vector3 bus;
        // Breaker near z=0.35, observatory forward, habitation and pressure node aft.
        public static int CabinSection(float z) => z < -5.1f ? 1 : z > 2.25f ? 2 : 0;
        public float CabinPower(float z) => bus[CabinSection(z)];
        public float AccentPower(float z) => Mathf.Lerp(.24f, 1f, CabinPower(z));

        void ResetLights()
        {
            busClaimed = false;
            bus = Vector3.zero;
            foreach (var s in lightSetups)
            {
                if (!s.light) continue;
                s.light.color = EmergencyWhite;
                s.light.intensity = s.baseIntensity * EmergencyLevel;
            }
        }

        // Local battery lamps keep the steps readable. Strong amber belongs to the fault beacons.
        static readonly Color EmergencyWhite = new Color(.82f, .72f, .59f);

        public void SetCabinBus(float core, float dome, float aft)
        {
            if (!IsPowerFixed) return;
            busClaimed = true;
            bus = new Vector3(core, dome, aft);
            foreach (var s in lightSetups)
            {
                if (!s.light) continue;
                float k = CabinPower(s.light.transform.position.z);
                s.light.color = Color.Lerp(EmergencyWhite, normalColor, k);
                s.light.intensity = Mathf.Lerp(s.baseIntensity * EmergencyLevel, Mathf.Max(normalIntensity, s.baseIntensity), k);
            }
        }

        void ShowResult()
        {
            if (resultShown) return;
            resultShown = true;

            // 结算页要在开窗动画之后才出现，并把科普卡收掉，避免两张面板叠在一起
            for (int i = 0; i < sciencePanels.Count; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);

            if (resultPanel != null)
            {
                resultPanel.SetActive(true);
                resultPanel.transform.SetAsLastSibling();   // 保证结算页盖在其它面板之上
            }
            if (resultSummaryText != null)
                resultSummaryText.text = string.Format("总耗时 {0:F1} 秒\n评级 {1}\n徽章：星穹巡检官 · 一级", TotalTime, Grade);
            Debug.Log("[C] 巡检完成，总耗时 " + TotalTime.ToString("F1") + " 秒，评级 " + Grade);
        }

        void HideEventPanels()
        {
            if (resultPanel != null) resultPanel.SetActive(false);
            for (int i = 0; i < sciencePanels.Count; i++)
                if (sciencePanels[i] != null) sciencePanels[i].SetActive(false);
        }

        void InvokeByConvention(string methodName)
        {
            foreach (var mb in FindObjectsOfType<MonoBehaviour>())
            {
                if (mb == null || mb == this) continue;
                var m = mb.GetType().GetMethod(methodName,
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, null, System.Type.EmptyTypes, null);
                if (m == null || m.ReturnType != typeof(void)) continue;
                try { m.Invoke(mb, null); }
                catch (System.Exception e) { Debug.LogWarning("[C] 调用 " + mb.GetType().Name + "." + methodName + " 失败：" + e.Message); }
            }
        }
    }

    /// <summary>与成员 B / D 约定的方法名，集中在此改名即可</summary>
    public static class CVars
    {
        public const string ReleaseSelectionMethod = "ReleaseSelection";
        public const string ResetStationMethod = "ResetStation";
        public const string ResetPropMethod = "ResetToSpawn";
        public const string ResetTargetMethod = "ResetForNewRound";
    }
}
