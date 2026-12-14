using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SpaceStationVR.EVA;
using SpaceStationVR.Integration;
using SpaceStationVR.Interaction;
using StarPatrol.UI;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Dawn
{
    // Per-station device behaviour: P-01 stand-by + breaker, L-02 filter lock ring, B-03 tray probe.
    // Completion still goes through the existing RepairStation restart event, so member B/C contracts stay intact.
    [DefaultExecutionOrder(960)]
    public sealed class StationOps : MonoBehaviour
    {
        public sealed class Extra
        {
            public string kind;
            public Transform pivot;
            public XRSimpleInteractable interactable;
            public Quaternion open;
            public Quaternion closed;
            public Vector3 openPos;
            public Vector3 closedPos;
            public bool done;
            public bool animating;
            public Renderer lamp;
            public Renderer flowFloat;
            public Vector3 flowLow;
            public Vector3 flowHigh;
        }

        public sealed class StationView
        {
            public string id;
            public int index;
            public RepairStation repair;
            public XRSocketInteractor socket;
            public XRBaseInteractable restart;
            public Transform root;
            public Transform prop;
            public ZeroGProp zeroG;
            public TMP_Text readout;
            public TMP_Text subtitleLine;
            public Canvas panel;
            public GameObject recall;
            public GameObject recallLabel;
            public TMP_Text restartLabel;
            public float lastTouchedAt;
            public float lastObservedAt;
            public RectTransform flowBar;
            public Vector3 panelAnchor;
            public Renderer[] lamps;
            public Color[] lampBaseColors;
            public Light cue;
            public Extra extra;
            public bool standby;
            public bool completed;
            public bool restartEnabled;
            public float lastHintAt;
            public string lastHint;
            public float completedAt;
            public Coroutine extraRoutine;
            public float lastHoverAngle = 180f;
            public bool socketSuppressed;
            public float suppressUntil;
            public float observeDwell;
            public float lastPressAt;
        }

        static readonly string[] Ids = { "Power", "LifeSupport", "BioLab" };
        static readonly string[] PropNames = { "Prop_BatteryCell", "Prop_O2Filter", "Prop_SpacePlantBox" };

        public static StationOps Instance { get; private set; }
        readonly List<StationView> stations = new List<StationView>();
        readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        StationMissionManager mission;
        EVADesktopPreviewController desktop;
        Transform eye;
        Transform overlay;
        bool installed;

        public IReadOnlyList<StationView> Stations => stations;
        public string LastHint { get; private set; } = "";
        public int CompletedCount => stations.Count(s => s.completed);

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (mission)
            {
                mission.OnMissionResetEvent.RemoveListener(HandleReset);
            }
            ReachGate.ReachBlocked -= HandleReachBlocked;
        }

        public bool Install(StationMissionManager manager, Transform view)
        {
            if (installed) return true;
            mission = manager;
            eye = view;
            desktop = FindObjectOfType<EVADesktopPreviewController>();
            var root = new GameObject("Dawn_StationOverlay");
            overlay = root.transform;
            var found = FindObjectsOfType<RepairStation>(true)
                .OrderBy(r => System.Array.IndexOf(Ids, r.StationId)).ToArray();
            if (found.Length < 3)
            {
                Debug.LogWarning("[Dawn] 站点操作：只找到 " + found.Length + " 个 RepairStation。");
                return false;
            }
            for (int i = 0; i < found.Length; i++)
            {
                var st = found[i];
                var view2 = new StationView
                {
                    id = st.StationId,
                    index = i,
                    repair = st,
                    socket = st.GetComponentInChildren<XRSocketInteractor>(true),
                    root = st.transform,
                    prop = FindNamed(PropNames[Mathf.Clamp(i, 0, 2)])?.transform
                };
                if (view2.prop) view2.zeroG = view2.prop.GetComponent<ZeroGProp>();
                view2.restart = st.GetComponentsInChildren<XRBaseInteractable>(true)
                    .FirstOrDefault(x => x && (x.name.Contains("Restart") || x.name.Contains("Launch")));
                // 兼容 RepairStation 挂在子节点、插槽/按钮在站点头下的层级。
                var stationParent = st.transform.parent;
                if (view2.socket == null && stationParent && stationParent.name.Contains(st.StationId))
                    view2.socket = stationParent.GetComponentInChildren<XRSocketInteractor>(true);
                if (view2.restart == null && stationParent && stationParent.name.Contains(st.StationId))
                    view2.restart = stationParent.GetComponentsInChildren<XRBaseInteractable>(true)
                        .FirstOrDefault(x => x && (x.name.Contains("Restart") || x.name.Contains("Launch")));
                Debug.Log("[Ops] 站点 " + view2.id + " found=" + found.Length +
                          " socket=" + (view2.socket ? view2.socket.name : "null") +
                          " restart=" + (view2.restart ? view2.restart.name : "null") +
                          " st=" + st.name + " parent=" + (stationParent ? stationParent.name : "null"));
                if (view2.socket == null || view2.restart == null)
                {
                    Debug.LogWarning("[Dawn] 站点 " + view2.id + " 缺少插槽或重启控件，跳过。");
                    continue;
                }
                // 仅收小能源站球形插槽触发体：避免空插槽截走红钮射线；生命/实验舱保持原尺寸。
                if (view2.id != "Power") goto SkipSocketShrink;
                foreach (var socketCollider in view2.socket.GetComponentsInChildren<Collider>(true))
                {
                    if (!socketCollider.isTrigger || !(socketCollider is SphereCollider sphere)) continue;
                    var scale = socketCollider.transform.lossyScale;
                    float maxScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                    if (sphere.radius * maxScale > .18f) sphere.radius = .18f / Mathf.Max(maxScale, .0001f);
                }
                SkipSocketShrink:
                stations.Add(view2);
                BuildPanel(view2);
                BuildLamps(view2);
                BuildCue(view2);
                view2.extra = BuildExtra(view2);
                if (view2.recall)
                {
                    var recallInteractable = view2.recall.GetComponent<XRBaseInteractable>();
                    if (recallInteractable) ReachGate.EnsureOn(recallInteractable);
                }
                ReachGate.EnsureOn(view2.restart);
                if (view2.extra.interactable)
                {
                    ReachGate.EnsureOn(view2.extra.interactable);
                    view2.extra.interactable.selectEntered.AddListener(_ => HandleExtraActivated(view2, "select"));
                    view2.extra.interactable.activated.AddListener(_ => HandleExtraActivated(view2, "activate"));
                }
                view2.restart.activated.AddListener(_ => OnRestartActivated(view2));
                if (view2.repair)
                {
                    view2.repair.RequireOperationBeforeRepair = mission.FullPatrol;
                    view2.repair.OperationReady = false;
                }
                view2.socket.selectEntered.AddListener(_ => HandleInsert(view2));
                view2.socket.selectExited.AddListener(_ => HandleRemove(view2));
                st.OnStationRepaired.AddListener(() => HandleRepaired(view2));
                SetRestartEnabled(view2, false);
            }
            if (stations.Count < 3)
            {
                Debug.LogWarning("[Dawn] 站点操作：有效站点不足 3 个。");
                return false;
            }
            foreach (var rail in FindObjectsOfType<StationInteriorHandrail>(true))
                if (rail && rail.Interactable) ReachGate.EnsureOn(rail.Interactable);
            ReachGate.ReachBlocked += HandleReachBlocked;
            mission.OnMissionResetEvent.AddListener(HandleReset);
            HandleReset();
            installed = true;
            return true;
        }

        // ---------------------------------------------------------------- state machine
        void EnsureExtra(StationView st)
        {
            if (st == null || st.extra != null) return;
            st.extra = BuildExtra(st);
            if (st.extra != null && st.extra.interactable)
            {
                ReachGate.EnsureOn(st.extra.interactable);
                st.extra.interactable.selectEntered.AddListener(_ => HandleExtraActivated(st, "select"));
                st.extra.interactable.activated.AddListener(_ => HandleExtraActivated(st, "activate"));
            }
        }

        void HandleInsert(StationView st)
        {
            if (st == null) return;
            EnsureExtra(st);
            if (st.completed || st.standby) return;
            if (st.lastHoverAngle >= 0f && st.lastHoverAngle > 110f)
            {
                StartCoroutine(RejectReversed(st));
                return;
            }
            if (st.extraRoutine != null) { StopCoroutine(st.extraRoutine); st.extraRoutine = null; }
            st.extra.animating = false;
            st.standby = true;
            st.lastTouchedAt = Time.time;
            st.extra.done = false;
            if (mission) mission.SetStage(st.index, StarPatrol.UI.StationMissionManager.StationStage.Inserted);
            DawnAudio.PlayAt("relay", SocketPoint(st), .55f);
            SetReadout(st, StandbyLine(st), StandbyTag(st), new Color(1f, .72f, .32f));
            SetFlowBar(st, .14f);
            if (mission && !mission.FullPatrol)
            {
                // Short version: parts are simplified, the extra device is optional.
                st.extra.done = true;
                if (mission) mission.SetStage(st.index, StarPatrol.UI.StationMissionManager.StationStage.Ready);
                if (st.repair) st.repair.OperationReady = true;
                SetRestartEnabled(st, true);
                SetRestartLabel(st, "重启");
                SetReadout(st, ShortReadyLine(st), "就绪 · 直接重启（短版）", new Color(.4f, .9f, 1f));
                Hint(st, "短版流程：零件就位，直接重启。", 2.6f);
            }
            else
            {
                // Full version: the red button is now available as the breaker close; RepairStation
                // still waits for OperationReady, so it cannot skip the breaker/cascade.
                if (st.repair) st.repair.OperationReady = false;
                SetRestartEnabled(st, true);
                string nextLabel = st.id == "Power" ? "合闸" : st.id == "LifeSupport" ? "锁环" : "自检";
                string nextTag = st.id == "Power" ? "就绪 · 按红色按钮合闸（或扳手柄）"
                    : st.id == "LifeSupport" ? "就绪 · 按红色按钮锁环（或扳手柄）"
                    : "就绪 · 按红色按钮自检（或按探头）";
                SetRestartLabel(st, nextLabel);
                SetReadout(st, StandbyLine(st), nextTag, new Color(1f, .72f, .32f));
                Hint(st, ExtraPrompt(st), 3.2f);
            }
        }

        IEnumerator RejectReversed(StationView st)
        {
            var grab = st.prop ? st.prop.GetComponent<XRGrabInteractable>() : null;
            var manager = FindObjectOfType<XRInteractionManager>();
            yield return null;
            if (manager && grab && st.socket.hasSelection) manager.SelectExit((IXRSelectInteractor)st.socket, (IXRSelectInteractable)grab);
            if (grab)
            {
                Vector3 away = eye ? (grab.transform.position - eye.position).normalized : Vector3.forward;
                grab.transform.position += away * .08f;
                if (grab.TryGetComponent<Rigidbody>(out var body)) body.velocity = away * .25f;
            }
            Hint(st, "装反了：触点朝里，双竖条对准再推。", 3.4f);
            DawnAudio.PlayAt("warn", SocketPoint(st), .45f);
            SetReadout(st, FaultLine(st), "装反 · 请换向", new Color(1f, .4f, .3f));
            st.lastHoverAngle = -1f;
        }

        void HandleRemove(StationView st)
        {
            if (st == null) return;
            EnsureExtra(st);
            if (st.completed) return;
            st.standby = false;
            st.lastTouchedAt = Time.time;
            st.extra.done = false;
            st.extra.animating = false;
            if (st.extraRoutine != null) { StopCoroutine(st.extraRoutine); st.extraRoutine = null; }
            SetRestartEnabled(st, false);
            ResetExtraVisual(st);
            if (mission) mission.SetStage(st.index, StarPatrol.UI.StationMissionManager.StationStage.Fault);
            SetReadout(st, FaultLine(st), FaultTag(st), new Color(1f, .58f, .3f));
        }

        void HandleRepaired(StationView st)
        {
            if (st == null) return;
            EnsureExtra(st);
            if (st.completed) return;
            st.completed = true;
            st.standby = true;
            st.lastTouchedAt = Time.time;
            st.completedAt = Time.time;
            st.extra.done = true;
            st.extra.animating = false;
            if (st.extraRoutine != null) { StopCoroutine(st.extraRoutine); st.extraRoutine = null; }
            if (st.extra.pivot)
            {
                st.extra.pivot.localRotation = st.extra.closed;
                if (st.extra.kind == "probe") st.extra.pivot.localPosition = st.extra.closedPos;
            }
            if (st.extra.flowFloat) st.extra.flowFloat.transform.localPosition = st.extra.flowHigh;
            SetFlowBar(st, .92f);
            SetRestartEnabled(st, false);
            if (st.repair) st.repair.OperationReady = false;
            SetRestartLabel(st, "完成");
            if (mission) mission.SetStage(st.index, StarPatrol.UI.StationMissionManager.StationStage.Online);
            SetReadout(st, DoneLine(st), "ONLINE · 复检正常", new Color(.35f, 1f, .62f));
            Hint(st, st.id == "Power" ? "能源复检正常，已完成。" : st.id == "LifeSupport" ? "生保流量正常，已完成。" : "补光正常，已完成。", 2.2f);
            DawnAudio.PlayAt("success", SocketPoint(st), .5f);
            StartCoroutine(Recheck(st));
        }

        IEnumerator Recheck(StationView st)
        {
            yield return new WaitForSeconds(.32f);
            for (int i = 0; i < 2; i++)
            {
                if (st.extra.lamp) st.extra.lamp.enabled = false;
                yield return new WaitForSeconds(.1f);
                if (st.extra.lamp) st.extra.lamp.enabled = true;
                yield return new WaitForSeconds(.1f);
            }
            DawnAudio.PlayAt("beep", SocketPoint(st), .3f, 1.18f);
            if (st.extra.flowFloat) st.extra.flowFloat.transform.localPosition = st.extra.flowHigh;
        }

        public bool TryExtra(string id)
        {
            var st = stations.FirstOrDefault(s => s.id == id);
            return st != null && TryExtra(st);
        }

        public StationView Find(string id) => stations.FirstOrDefault(s => s.id == id);

        public string ReadoutText(string id)
        {
            var st = Find(id);
            return st != null && st.readout ? st.readout.text : "";
        }

        public string ReadoutTag(string id)
        {
            var st = Find(id);
            return st != null && st.subtitleLine ? st.subtitleLine.text : "";
        }

        public bool IsStandby(string id) => Find(id)?.standby ?? false;

        public bool IsExtraDone(string id) => Find(id)?.extra.done ?? false;

        public bool IsCompleted(string id) => Find(id)?.completed ?? false;

        public bool RestartEnabled(string id) => Find(id)?.restartEnabled ?? false;

        public TMP_Text PanelFor(string id) => Find(id)?.readout;
        public bool IsSocketSuppressed(string id) => Find(id)?.socketSuppressed ?? false;
        public Transform RecallTransform(string id) => Find(id)?.recall ? Find(id).recall.transform : null;
        public Transform ExtraTransform(string id) => Find(id)?.extra?.interactable ? Find(id).extra.interactable.transform : null;

        bool TryExtra(StationView st)
        {
            if (st.completed) return false;
            if (!st.standby)
            {
                string line = st.id == "Power" ? "先接入电池，再合闸。" :
                    st.id == "LifeSupport" ? "先装入滤芯，再锁紧。" : "先放好培养盒，再做自检。";
                Hint(st, line, 3f);
                DawnAudio.PlayAt("warn", SocketPoint(st), .4f);
                FlashLamp(st, new Color(1f, .25f, .2f));
                return false;
            }
            if (st.extra.done) return true;
            if (st.extra.animating) return false;
            if (st.extraRoutine != null) StopCoroutine(st.extraRoutine);
            st.extraRoutine = StartCoroutine(AnimateExtra(st));
            return true;
        }

        IEnumerator AnimateExtra(StationView st)
        {
            var extra = st.extra;
            extra.animating = true;
            string sound = extra.kind == "breaker" ? "breaker" : extra.kind == "ring" ? "ratchet" : "beep";
            DawnAudio.PlayAt(sound, SocketPoint(st), .55f);
            float duration = extra.kind == "ring" ? .5f : extra.kind == "probe" ? .22f : .32f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / duration);
                if (extra.kind == "probe")
                {
                    // 按压式：沿轴向推进再回弹，不做旋转。
                    if (extra.pivot) extra.pivot.localPosition = Vector3.Lerp(extra.openPos, extra.closedPos, k);
                    if (extra.lamp) extra.lamp.enabled = ((int)(t * 26f)) % 2 == 0;
                }
                else
                {
                    if (extra.pivot) extra.pivot.localRotation = Quaternion.Slerp(extra.open, extra.closed, k);
                    if (extra.lamp) extra.lamp.enabled = ((int)(t * 18f)) % 2 == 0;
                }
                yield return null;
            }
            if (extra.pivot)
            {
                extra.pivot.localRotation = extra.closed;
                if (extra.kind == "probe") extra.pivot.localPosition = extra.closedPos;
            }
            if (extra.lamp) extra.lamp.enabled = true;
            if (extra.flowFloat) extra.flowFloat.transform.localPosition = extra.flowHigh;
            SetFlowBar(st, .6f);
            extra.done = true;
            extra.animating = false;
            st.extraRoutine = null;
            SetReadout(st, ExtraDoneLine(st), "就绪 · 按下重启确认", new Color(.4f, .9f, 1f));
            if (st.id == "LifeSupport") Hint(st, "锁环到位，白线对齐，流量上来了。按下重启。", 3.4f);
            else if (st.id == "BioLab") Hint(st, "探头已上线。按下启动，确认补光。", 3.4f);
            SetRestartEnabled(st, true);
            if (st.repair) st.repair.OperationReady = true;
            SetRestartLabel(st, st.id == "BioLab" ? "启动" : "重启");
            if (mission) mission.SetStage(st.index, StarPatrol.UI.StationMissionManager.StationStage.Ready);
            if (st.id == "Power") DawnAudio.PlayAt("breaker", SocketPoint(st), .35f, .94f);
        }

        // The breaker handle doubles as the "close" key: it completes through the same restart path.
        IEnumerator ForwardToRestart(StationView st)
        {
            float deadline = Time.time + 2f;
            while (!st.extra.done && Time.time < deadline) yield return null;
            if (st.completed || !st.extra.done) yield break;
            if (st.restart && st.restart.enabled)
                st.restart.activated.Invoke(new ActivateEventArgs());
            else
                Debug.LogWarning("[Dawn] 站点 " + st.id + " 的重启控件不可用，合闸未提交。");
        }

        public void HandleExtraActivated(StationView st, string source = "ui")
        {
            if (st == null) return;
            if (Time.time - st.lastPressAt < .32f) return;
            st.lastPressAt = Time.time;
            st.lastTouchedAt = Time.time;
            // 已就绪时再按本设备控件等同“确认重启”：零件可能挡住红色按钮，这是可达辅助。
            if (st.extra.done)
            {
                if (!st.completed && st.restartEnabled) StartCoroutine(ForwardToRestart(st));
                return;
            }
            if (!TryExtra(st)) return;
            if (st.extra.kind == "breaker") StartCoroutine(ForwardToRestart(st));
        }

        void RefreshRecall(StationView st)
        {
            if (!st.recall) return;
            bool available = !st.completed && st.zeroG != null && !st.zeroG.IsInserted && !st.zeroG.IsGrabbed;
            if (st.recall.activeSelf != available) st.recall.SetActive(available);
            if (st.recallLabel && st.recallLabel.activeSelf != available) st.recallLabel.SetActive(available);
        }

        bool SuppressSocket(StationView st, bool suppress)
        {
            if (!st.socket || st.socket.hasSelection) return false;
            if (st.socketSuppressed == suppress) return false;
            st.socketSuppressed = suppress;
            st.socket.enabled = !suppress;
            if (suppress) st.suppressUntil = Time.time + 1.2f;
            return true;
        }

        void TrackDirection(StationView st)
        {
            var grab = st.prop ? st.prop.GetComponent<XRGrabInteractable>() : null;
            bool inserted = st.zeroG && st.zeroG.IsInserted;
            if (st.socket && st.socket.hasSelection) st.socketSuppressed = false;
            if (!grab || st.completed || inserted)
            {
                st.lastHoverAngle = -1f;
                if (st.socket && !st.socket.hasSelection && Time.time > st.suppressUntil) SuppressSocket(st, false);
                return;
            }
            var attach = st.socket.attachTransform ? st.socket.attachTransform : st.socket.transform;
            if (grab.isSelected) st.lastTouchedAt = Time.time;
            st.lastHoverAngle = Quaternion.Angle(grab.transform.rotation, attach.rotation);
            float distance = Vector3.Distance(grab.transform.position, SocketPoint(st));
            if (distance > .75f)
            {
                if (Time.time > st.suppressUntil) SuppressSocket(st, false);
                return;
            }
            if (st.lastHoverAngle > 110f)
            {
                // 反向：先锁住插槽，避免“松手也对上”的自动吸附；给出换向提示。
                bool changed = SuppressSocket(st, true);
                if (changed || Time.time - st.lastHintAt > 1.5f) Hint(st, "装反了：触点朝里，双竖条对准再推。", 3.2f);
                return;
            }
            if (Time.time > st.suppressUntil) SuppressSocket(st, false);
            // 接近正确角度时柔和吸附；桌面已由控制器对齐，不重复扭。
            if (grab.isSelected && st.lastHoverAngle > 32f && !(desktop && desktop.HeldProp == grab))
                grab.transform.rotation = Quaternion.Slerp(grab.transform.rotation, attach.rotation, Time.deltaTime * 4.5f);
        }

        float lastReachHint;

        void OnRestartActivated(StationView st)
        {
            if (!mission || !mission.IsMissionRunning || st.completed) return;
            if (!mission.FullPatrol) return;                 // 短版由 RepairStation 直接完成
            if (st.extra != null && st.extra.done) return;   // 已合闸，交给 RepairStation 提交
            if (st.standby) HandleExtraActivated(st, "restart");
            else Hint(st, "先把零件放入插槽，再按按钮。", 2.6f);
        }

        /// <summary>只清除站点自己的临时锁槽；其它原因禁用的插槽保持禁用。</summary>
        public bool ClearSocketSuppression(XRSocketInteractor socket)
        {
            var st = socket ? stations.FirstOrDefault(s => s.socket == socket) : null;
            if (st == null || !st.socketSuppressed) return false;
            st.socketSuppressed = false;
            st.suppressUntil = 0f;
            if (st.socket) st.socket.enabled = true;
            return true;
        }

        void HandleReachBlocked()
        {
            if (Time.time - lastReachHint < 2f) return;
            lastReachHint = Time.time;
        }

        void PlaceFrontControls(StationView st)
        {
            if (!st.restart || !st.socket) return;
            var socketPos = SocketPoint(st);
            var panelPos = st.panel ? st.panel.transform.position : socketPos + Vector3.forward;
            var outward = panelPos - socketPos;
            outward.y = 0f;
            if (outward.sqrMagnitude < .01f) outward = Vector3.forward;
            outward.Normalize();
            var right = Vector3.Cross(Vector3.up, outward).normalized;
            var target = panelPos + right * .22f - Vector3.up * .22f;
            var button = st.restart.transform;
            var delta = target - button.position;
            button.position = target;
            foreach (var suffix in new[] { "_Collar", "_HazardRing" })
            {
                var sibling = button.parent ? button.parent.Find(button.name + suffix) : null;
                if (sibling) sibling.position += delta;
            }

            var rot = Quaternion.LookRotation(-outward, Vector3.up);
            var canvas = DawnFonts.WorldCanvas(overlay, target - Vector3.up * .15f, rot, 240f, 52f);
            canvas.transform.localScale = Vector3.one * .0012f;
            var bg = new GameObject("Bg", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
            bg.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)bg.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            bg.color = new Color(.03f, .06f, .08f, .72f);
            bg.raycastTarget = false;
            st.restartLabel = DawnFonts.Label(canvas.transform, "RestartLabel", 220f, 46f, 26f);
            st.restartLabel.text = "合闸";
        }

        void SetRestartLabel(StationView st, string text)
        {
            if (!st.restartLabel) return;
            if (st.restartLabel.text != text) st.restartLabel.text = text;
            st.restartLabel.color = text == "合闸" ? new Color(1f, .78f, .36f)
                : text == "完成" ? new Color(.5f, 1f, .7f) : new Color(.75f, .95f, 1f);
        }

        void SetRestartEnabled(StationView st, bool enabled)
        {
            if (!st.restart) return;
            st.restartEnabled = enabled;
            // 红钮始终可点：未就绪时只给视觉提示，不提交；避免“点了没反应”。
            if (!st.restart.enabled) st.restart.enabled = true;
        }

        // ---------------------------------------------------------------- reset
        void HandleReset()
        {
            StopAllCoroutines();
            if (desktop && desktop.HeldProp) desktop.ReleaseHeldProp(true);
            foreach (var st in stations)
            {
                st.standby = false;
                st.completed = false;
                st.completedAt = 0f;
                st.extra.done = false;
                st.extra.animating = false;
                st.extraRoutine = null;
                st.observeDwell = 0f;
                st.lastHoverAngle = -1f;
                st.lastPressAt = 0f;
                st.lastTouchedAt = 0f;
                st.lastObservedAt = 0f;
                st.lastHint = "";
                st.lastHintAt = 0f;
                if (st.socket)
                {
                    st.socketSuppressed = false;
                    st.socket.enabled = true;
                }
                if (st.extra.flowFloat) st.extra.flowFloat.transform.localPosition = st.extra.flowLow;
                SetFlowBar(st, .06f);
                if (mission) mission.SetStage(st.index, StarPatrol.UI.StationMissionManager.StationStage.Fault);
                ResetExtraVisual(st);
                SetRestartEnabled(st, false);
                if (st.repair)
                {
                    st.repair.RequireOperationBeforeRepair = mission && mission.FullPatrol;
                    st.repair.OperationReady = false;
                }
                SetRestartLabel(st, mission && mission.FullPatrol ? "合闸" : "重启");
                SetReadout(st, FaultLine(st), FaultTag(st), new Color(1f, .58f, .3f));
            }
            LastHint = "";
        }

        public void ResetForNewRound() => HandleReset();

        void ResetExtraVisual(StationView st)
        {
            var extra = st.extra;
            if (extra.pivot)
            {
                extra.pivot.localRotation = extra.open;
                if (extra.kind == "probe") extra.pivot.localPosition = extra.openPos;
            }
            if (extra.lamp) extra.lamp.enabled = true;
            if (extra.flowFloat) extra.flowFloat.transform.localPosition = extra.flowLow;
        }

        // ---------------------------------------------------------------- per-frame guidance
        void Update()
        {
            if (!installed || !mission) return;
            var held = HeldProp();
            for (int i = 0; i < stations.Count; i++)
            {
                var st = stations[i];
                // 自愈：运行期晚生成/重命名时补回零件与 ZeroGProp 引用。
                if (st.prop == null) st.prop = FindNamed(PropNames[Mathf.Clamp(st.index, 0, 2)])?.transform;
                if (st.zeroG == null && st.prop) st.zeroG = st.prop.GetComponent<ZeroGProp>();
                // Direct mission API paths (editor smoke tests, quick demos) must still settle the device.
                if (!st.completed && IsFixed(st.index)) HandleRepaired(st);
                if (!st.completed && st.restartLabel)
                {
                    string expected = st.extra != null && st.extra.done ? (st.id == "BioLab" ? "启动" : "重启")
                        : st.standby ? (st.id == "Power" ? "合闸" : st.id == "LifeSupport" ? "锁环" : "自检")
                        : (mission.FullPatrol ? "合闸" : "重启");
                    if (st.restartLabel.text != expected) SetRestartLabel(st, expected);
                }
                var color = st.completed ? new Color(.3f, 1f, .6f) :
                    st.extra.done ? new Color(.35f, .9f, 1f) :
                    st.standby ? new Color(1f, .74f, .3f) : new Color(1f, .52f, .26f);
                float speed = st.extra.done && !st.completed ? 7f : 2.4f;
                float pulse = st.completed ? 1f : .55f + .45f * Mathf.Sin(Time.time * speed + i);
                ApplyLamps(st, color * (.5f + .5f * pulse));
                if (st.panel && eye)
                {
                    var to = st.panel.transform.position - eye.position;
                    to.y = 0f;
                    if (to.sqrMagnitude > .04f)
                        st.panel.transform.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
                }
                if (st.cue)
                {
                    st.cue.enabled = !st.completed;
                    if (!st.completed) st.cue.intensity = st.standby ? .32f : .42f + .28f * Mathf.Sin(Time.time * 3.1f + i);
                }

                if (held && st.zeroG && !st.completed)
                {
                    float distance = Vector3.Distance(held.transform.position, SocketPoint(st));
                    if (distance < .6f)
                    {
                        ApplyLamps(st, new Color(.35f, .95f, 1f) * (1.1f + .3f * Mathf.Sin(Time.time * 9f)));
                        if (held.name != PropNames[i] && Time.time - st.lastHintAt > 6f)
                        {
                            Hint(st, "这个槽口不兼容，核对零件编号。", 3f);
                        }
                    }
                }

                TrackDirection(st);
                RefreshRecall(st);

                // 观察：只有盯住站点读数屏并停留，才算“读到故障”；修好不会自动记。
                if (!st.completed && mission.FullPatrol && !mission.IsDiagnosed(st.index) && eye && st.readout)
                {
                    var toRead = st.readout.transform.position - eye.position;
                    if (toRead.sqrMagnitude < 9f && Vector3.Dot(eye.forward, toRead.normalized) > .92f)
                        st.observeDwell += Time.deltaTime;
                    else
                        st.observeDwell = 0f;
                    if (st.observeDwell > .35f)
                    {
                        mission.Diagnose(st.index);
                        st.lastObservedAt = Time.time;
                        Hint(st, "已读到故障码。取件后按设备上的下一步操作。", 2.6f);
                        st.observeDwell = 0f;
                    }
                }

                if (!st.completed && st.extra.done && !st.restartEnabled) SetRestartEnabled(st, true);
            }

            AutoRecall();
            if (mission.IsMissionComplete) return;
        }

        XRGrabInteractable HeldProp()
        {
            if (desktop && desktop.HeldProp) return desktop.HeldProp;
            foreach (var st in stations)
                if (st.zeroG && st.zeroG.IsGrabbed) return st.prop.GetComponent<XRGrabInteractable>();
            return null;
        }

        void AutoRecall()
        {
            foreach (var st in stations)
            {
                if (!st.prop || st.completed) continue;
                var pos = st.prop.position;
                if (pos.y > -2.5f && pos.y < 3.5f && st.prop.gameObject.activeInHierarchy) continue;
                Recall(st, silent: true);
            }
        }

        public bool TryRecall(string id)
        {
            var st = stations.FirstOrDefault(s => s.id == id);
            if (st == null) return false;
            return Recall(st, silent: false);
        }

        bool Recall(StationView st, bool silent)
        {
            if (st.completed || !st.prop) return false;
            if (st.zeroG && (st.zeroG.IsGrabbed || st.zeroG.IsInserted)) return false;
            var camera = Camera.main;
            if (!camera) return false;
            var target = camera.transform.position + camera.transform.forward * .46f - Vector3.up * .12f;
            if (st.zeroG) st.zeroG.ReleaseSelection();
            st.lastTouchedAt = Time.time;
            st.prop.position = target;
            var body = st.prop.GetComponent<Rigidbody>();
            if (body)
            {
                body.position = target;
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            DawnAudio.PlayAt("servo", target, .35f);
            if (!silent)
            {
                Hint(st, "备件已召回，在你面前。", 2.4f);
            }
            return true;
        }

        // ---------------------------------------------------------------- visuals
        void BuildPanel(StationView st)
        {
            // Anchor the readout above the station's own button, 20 cm off the cabinet face.
            var outward = st.id == "Power" ? Vector3.left : st.id == "LifeSupport" ? Vector3.right : Vector3.forward;
            // Holographic service panel floating clear of the physical controls.
            var position = st.id == "Power" ? new Vector3(1.16f, .06f, 1.3f) :
                st.id == "LifeSupport" ? new Vector3(-1.16f, .1f, -1.62f) : new Vector3(-.92f, .06f, -6.08f);
            st.panelAnchor = position;
            var rotation = Quaternion.LookRotation(-outward, Vector3.up);
            st.panel = DawnFonts.WorldCanvas(overlay, position, rotation, 500f, 100f);
            st.panel.name = "Dawn_Readout_" + st.id;
            var bg = new GameObject("Bg", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
            bg.transform.SetParent(st.panel.transform, false);
            var rect = (RectTransform)bg.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            bg.color = new Color(.01f, .035f, .05f, .82f);
            bg.raycastTarget = false;
            st.readout = DawnFonts.Label(st.panel.transform, "Value", 470f, 44f, 30f);
            st.readout.alignment = TextAlignmentOptions.Top;
            st.readout.rectTransform.anchoredPosition = new Vector2(0f, 24f);
            st.subtitleLine = DawnFonts.Label(st.panel.transform, "Tag", 470f, 46f, 23f);
            st.subtitleLine.rectTransform.anchoredPosition = new Vector2(0f, -38f);

            if (st.id == "LifeSupport")
            {
                // 流量条与读数同屏，避免实体浮标被柜体/手柄挡住后读不到。
                var barBg = new GameObject("FlowBarBg", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
                barBg.transform.SetParent(st.panel.transform, false);
                barBg.rectTransform.anchoredPosition = new Vector2(208f, -4f);
                barBg.rectTransform.sizeDelta = new Vector2(30f, 64f);
                barBg.color = new Color(.06f, .1f, .13f, .95f);
                barBg.raycastTarget = false;
                var bar = new GameObject("FlowBarFill", typeof(RectTransform)).AddComponent<UnityEngine.UI.Image>();
                bar.transform.SetParent(st.panel.transform, false);
                bar.rectTransform.anchoredPosition = new Vector2(208f, -26f);
                bar.rectTransform.sizeDelta = new Vector2(20f, 8f);
                bar.color = new Color(.35f, .95f, 1f, 1f);
                bar.raycastTarget = false;
                st.flowBar = bar.rectTransform;
                var barLabel = DawnFonts.Label(st.panel.transform, "FlowLabel", 48f, 20f, 15f);
                barLabel.rectTransform.anchoredPosition = new Vector2(208f, 28f);
                barLabel.text = "流量";
                barLabel.color = new Color(.55f, .9f, 1f);
            }

            // Recall control under the readout keeps a lost part recoverable without walking back.
            var positionBelow = position + Vector3.up * .2f;
            var recall = Primitive(PrimitiveType.Cube, "Recall_" + st.id, overlay, positionBelow, rotation,
                new Vector3(.22f, .06f, .012f));
            recall.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Titanium");
            var interactable = recall.AddComponent<XRSimpleInteractable>();
            interactable.interactionLayers = st.restart.interactionLayers;
            recall.layer = st.restart.gameObject.layer;
            recall.AddComponent<BoxCollider>().size = new Vector3(1.2f, 2.6f, 8f);
            st.recall = recall;
            interactable.activated.AddListener(_ => TryRecall(st.id));
            interactable.selectEntered.AddListener(_ => TryRecall(st.id));
            var labelCanvas = DawnFonts.WorldCanvas(overlay, positionBelow + outward * .016f, rotation, 380f, 72f);
            labelCanvas.transform.localScale = Vector3.one * .002f;
            st.recallLabel = labelCanvas.gameObject;
            var label = DawnFonts.Label(labelCanvas.transform, "RecallLabel", 350f, 64f, 32f);
            label.text = "召回配件";
            label.color = new Color(.86f, .93f, 1f);
        }

        void BuildCue(StationView st)
        {
            // Amber breathing light above the cabinet: the one fault cue a player can spot from the berth.
            var go = new GameObject("Dawn_Cue_" + st.id);
            go.transform.SetParent(overlay, false);
            go.transform.position = SocketPoint(st) + Vector3.up * .34f + Vector3.forward * .12f;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, .62f, .24f);
            light.range = st.id == "Power" ? 3.2f : 2.4f;
            light.intensity = .55f;
            light.shadows = LightShadows.None;
            st.cue = light;
        }

        void BuildLamps(StationView st)
        {
            var lamps = st.root.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.name.Contains("Status") || r.name.Contains("GlowRing"))
                .Take(4).ToArray();
            st.lamps = lamps;
            st.lampBaseColors = new Color[lamps.Length];
            for (int i = 0; i < lamps.Length; i++)
            {
                var material = lamps[i].material;
                material.EnableKeyword("_EMISSION");
                st.lampBaseColors[i] = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.white;
            }
        }

        void ApplyLamps(StationView st, Color color)
        {
            if (st.lamps == null) return;
            for (int i = 0; i < st.lamps.Length; i++)
            {
                var lamp = st.lamps[i];
                if (!lamp) continue;
                var block = new MaterialPropertyBlock();
                lamp.GetPropertyBlock(block);
                block.SetColor("_BaseColor", Color.Lerp(st.lampBaseColors[i], color, .7f));
                block.SetColor("_EmissionColor", color * 1.6f);
                lamp.SetPropertyBlock(block);
            }
        }

        void FlashLamp(StationView st, Color color)
        {
            ApplyLamps(st, color);
        }

        Extra BuildExtra(StationView st)
        {
            switch (st.id)
            {
                case "Power": return BuildBreaker(st);
                case "LifeSupport": return BuildLockRing(st);
                default: return BuildProbe(st);
            }
        }

        Extra BuildBreaker(StationView st)
        {
            var pivot = new GameObject("Dawn_Breaker").transform;
            pivot.SetParent(overlay, false);
            pivot.position = new Vector3(1.393f, -.10f, 1.02f);
            pivot.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            var plate = Primitive(PrimitiveType.Cube, "Plate", pivot, Vector3.zero, Quaternion.identity, new Vector3(.17f, .22f, .025f));
            plate.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Dark_Metal");
            var armPivot = new GameObject("Arm").transform;
            armPivot.SetParent(pivot, false);
            armPivot.localPosition = new Vector3(0f, -.02f, .035f);
            var arm = Primitive(PrimitiveType.Cube, "Dawn_Breaker_Handle", armPivot, new Vector3(0f, -.095f, 0f),
                Quaternion.identity, new Vector3(.04f, .19f, .04f));
            arm.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Hazard_Amber");
            var knob = Primitive(PrimitiveType.Sphere, "Knob", arm.transform, new Vector3(0f, -.5f, 0f), Quaternion.identity, Vector3.one * .055f);
            knob.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Btn_Red");
            var simple = arm.AddComponent<XRSimpleInteractable>();
            simple.interactionLayers = st.restart.interactionLayers;
            arm.layer = st.restart.gameObject.layer;
            arm.AddComponent<BoxCollider>().size = new Vector3(2.6f, 1.35f, 2.6f);
            var extra = new Extra
            {
                kind = "breaker",
                pivot = armPivot,
                interactable = simple,
                open = Quaternion.Euler(38f, 0f, 0f),
                closed = Quaternion.Euler(-26f, 0f, 0f),
                openPos = Vector3.zero,
                closedPos = Vector3.zero
            };
            armPivot.localRotation = extra.open;
            return extra;
        }

        Extra BuildLockRing(StationView st)
        {
            var pivot = new GameObject("Dawn_LockRing").transform;
            pivot.SetParent(overlay, false);
            pivot.position = SocketPoint(st) + new Vector3(.16f, 0f, 0f);
            pivot.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            var ring = new GameObject("Ring").transform;
            ring.SetParent(pivot, false);
            for (int i = 0; i < 10; i++)
            {
                float angle = i * 36f;
                var seg = Primitive(PrimitiveType.Cube, "Seg" + i, ring,
                    Quaternion.Euler(0f, 0f, angle) * new Vector3(.15f, 0f, 0f),
                    Quaternion.Euler(0f, 0f, angle), new Vector3(.055f, .018f, .018f));
                seg.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Titanium");
            }
            var mark = Primitive(PrimitiveType.Cube, "Mark", ring, new Vector3(0f, .15f, .004f), Quaternion.identity, new Vector3(.02f, .05f, .012f));
            mark.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Glow_Amber");

            // 操作手柄独立安装在柜面，避免被滤芯挡住射线；按下后锁环本体转动。
            var lever = new GameObject("Dawn_LockRing_Lever").transform;
            lever.SetParent(overlay, false);
            lever.position = SocketPoint(st) + new Vector3(.02f, -.46f, .3f);
            lever.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            var leverPlate = Primitive(PrimitiveType.Cube, "LeverPlate", lever, Vector3.zero, Quaternion.identity, new Vector3(.09f, .12f, .02f));
            leverPlate.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Dark_Metal");
            var handle = Primitive(PrimitiveType.Cube, "Dawn_LockRing_Handle", lever, new Vector3(0f, -.03f, .03f), Quaternion.identity, new Vector3(.035f, .1f, .035f));
            handle.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Hazard_Amber");
            var knob = Primitive(PrimitiveType.Sphere, "RingKnob", handle.transform, new Vector3(0f, -.55f, 0f), Quaternion.identity, Vector3.one * .045f);
            knob.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Btn_Red");
            var label = DawnFonts.Label(PlaceLabel(lever.position + Vector3.up * .38f, lever.rotation), "RingLabel", 300f, 60f, 30f);
            label.text = "锁环";
            var simple = handle.AddComponent<XRSimpleInteractable>();
            simple.interactionLayers = st.restart.interactionLayers;
            handle.layer = st.restart.gameObject.layer;
            handle.AddComponent<BoxCollider>().size = new Vector3(2.4f, 1.6f, 2.4f);
            var extra = new Extra
            {
                kind = "ring",
                pivot = ring,
                interactable = simple,
                open = Quaternion.identity,
                closed = Quaternion.Euler(0f, 0f, 54f),
                openPos = Vector3.zero,
                closedPos = Vector3.zero
            };
            st.extra = extra;
            BuildFlowGauge(st, pivot);
            return extra;
        }

        void BuildFlowGauge(StationView st, Transform socketPivot)
        {
            var root = new GameObject("Dawn_FlowGauge").transform;
            root.SetParent(overlay, false);
            root.position = socketPivot.position + new Vector3(0f, -.02f, -.22f);
            root.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            var back = Primitive(PrimitiveType.Cube, "Back", root, Vector3.zero, Quaternion.identity, new Vector3(.07f, .26f, .02f));
            back.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Dark_Metal");
            for (int i = 0; i < 3; i++)
            {
                var mark = Primitive(PrimitiveType.Cube, "Mark" + i, root, new Vector3(0f, -.08f + i * .08f, -.012f),
                    Quaternion.identity, new Vector3(.05f, .004f, .002f));
                mark.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Titanium");
            }
            var floatGo = Primitive(PrimitiveType.Cube, "Float", root, new Vector3(0f, -.09f, -.004f),
                Quaternion.identity, new Vector3(.045f, .03f, .012f));
            floatGo.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Glow_Green");
            if (st.extra != null)
            {
                st.extra.flowFloat = floatGo.GetComponent<MeshRenderer>();
                st.extra.flowLow = new Vector3(0f, -.09f, -.004f);
                st.extra.flowHigh = new Vector3(0f, .065f, -.004f);
            }
            var label = DawnFonts.Label(PlaceLabel(root.position + Vector3.up * .17f, root.rotation), "FlowLabel", 200f, 40f, 22f);
            label.text = "流量";
        }

        Extra BuildProbe(StationView st)
        {
            var pivot = new GameObject("Dawn_Probe").transform;
            pivot.SetParent(overlay, false);
            pivot.position = SocketPoint(st) + new Vector3(0f, .07f, .3f);
            pivot.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            var body = Primitive(PrimitiveType.Cylinder, "Dawn_ProbeButton", pivot, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), new Vector3(.06f, .012f, .06f));
            body.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor("Mat_Hazard_Amber");
            var lamp = Primitive(PrimitiveType.Sphere, "ProbeLamp", pivot, new Vector3(0f, .05f, -.01f), Quaternion.identity, Vector3.one * .022f);
            var lampRenderer = lamp.GetComponent<MeshRenderer>();
            lampRenderer.sharedMaterial = MaterialFor("Mat_Glow_Amber");
            var label = DawnFonts.Label(PlaceLabel(pivot.position + Vector3.up * .12f, pivot.rotation), "ProbeLabel", 300f, 60f, 30f);
            label.text = "探头自检";
            var simple = body.AddComponent<XRSimpleInteractable>();
            simple.interactionLayers = st.restart.interactionLayers;
            body.layer = st.restart.gameObject.layer;
            body.AddComponent<BoxCollider>().size = new Vector3(3.2f, 1.2f, 3.2f);
            var extra = new Extra
            {
                kind = "probe",
                pivot = body.transform,
                interactable = simple,
                open = Quaternion.identity,
                closed = Quaternion.identity,
                openPos = Vector3.zero,
                closedPos = new Vector3(0f, 0f, -.014f),
                lamp = lampRenderer
            };
            return extra;
        }

        Transform PlaceLabel(Vector3 worldPosition, Quaternion rotation)
        {
            // World canvases read correctly from their -Z side, so the label faces back toward the corridor.
            var canvas = DawnFonts.WorldCanvas(overlay, worldPosition, rotation * Quaternion.Euler(0f, 180f, 0f), 300f, 60f);
            canvas.transform.localScale = Vector3.one * .0016f;
            return canvas.transform;
        }

        // ---------------------------------------------------------------- helpers
        bool IsFixed(int index)
        {
            switch (index)
            {
                case 0: return mission.IsPowerFixed;
                case 1: return mission.IsLifeFixed;
                default: return mission.IsBioFixed;
            }
        }

        Vector3 SocketPoint(StationView st) => st.socket ? st.socket.transform.position : st.root.position;

        static Transform FindNamed(string name)
        {
            foreach (var t in FindObjectsOfType<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Quaternion localRotation, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = scale;
            var collider = go.GetComponent<Collider>();
            if (collider) Destroy(collider);
            return go;
        }

        Material MaterialFor(string name)
        {
            if (materials.TryGetValue(name, out var found) && found) return found;
            foreach (var renderer in FindObjectsOfType<Renderer>(true))
            {
                var shared = renderer.sharedMaterial;
                if (shared && shared.name == name)
                {
                    materials[name] = shared;
                    return shared;
                }
            }
            var created = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            created.name = "Dawn_" + name;
            created.color = name.Contains("Glow") ? new Color(1f, .7f, .3f) : new Color(.35f, .36f, .38f);
            materials[name] = created;
            return created;
        }

        static string FaultLine(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "P-01  电池欠压  18.6 V";
                case "LifeSupport": return "L-02  滤芯堵塞  0.4 L/min";
                default: return "B-03  培养盒离线";
            }
        }

        static string FaultTag(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "琥珀待处理 · 读屏由你判断";
                case "LifeSupport": return "浮标低于刻线";
                default: return "叶片半暗 · 探头离线";
            }
        }

        static string StandbyLine(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "P-01  待机  28.1 V";
                case "LifeSupport": return "L-02  已装载  待测";
                default: return "B-03  培养盒就位";
            }
        }

        static string StandbyTag(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "待机 · 拉右侧手柄合闸";
                case "LifeSupport": return "已装载 · 转锁环对齐白线";
                default: return "已就位 · 按探头自检";
            }
        }

        static string ShortReadyLine(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "P-01  已接入 · 待重启";
                case "LifeSupport": return "L-02  已装载 · 待重启";
                default: return "B-03  已装入 · 待启动";
            }
        }

        static string ExtraDoneLine(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "P-01  合闸位  28.1 V";
                case "LifeSupport": return "L-02  锁环到位  待测";
                default: return "B-03  探头在线  320 lx";
            }
        }

        static string DoneLine(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "P-01  母线 28.4 V";
                case "LifeSupport": return "L-02  流量 1.8 L/min";
                default: return "B-03  探头在线  320 lx";
            }
        }

        static string ExtraPrompt(StationView st)
        {
            switch (st.id)
            {
                case "Power": return "电池已接入。按红色按钮或扳右侧手柄合闸。";
                case "LifeSupport": return "滤芯到位。按红色按钮或扳锁环手柄，让白线对齐。";
                default: return "培养盒到位。按红色按钮或按补光探头自检。";
            }
        }

        static void SetFlowBar(StationView st, float t)
        {
            if (st.flowBar == null) return;
            float h = Mathf.Lerp(8f, 52f, Mathf.Clamp01(t));
            st.flowBar.sizeDelta = new Vector2(20f, h);
            st.flowBar.anchoredPosition = new Vector2(208f, -34f + h * .5f);
        }

        void SetReadout(StationView st, string line, string tag, Color tagColor)
        {
            if (st.readout) st.readout.text = line;
            if (st.subtitleLine)
            {
                st.subtitleLine.text = "";
                if (st.subtitleLine.gameObject.activeSelf) st.subtitleLine.gameObject.SetActive(false);
            }
        }

        void Hint(StationView st, string text, float seconds)
        {
            st.lastHint = text;
            st.lastHintAt = Time.time;
            LastHint = text;
        }
    }
}
