#if UNITY_EDITOR
using System.Collections;
using System.Text;
using UnityEngine;

namespace StarPatrol.UI
{
    /// <summary>
    /// 只在编辑器里跑的联调冒烟测试：自动进入 Play，跑两轮完整巡检并断言。
    /// 由「成员 C 冒烟测试」菜单或命令行 -executeMethod MemberCSmokeTest.BatchSmoke 触发（Armed 才生效）。
    /// 打真机包时整文件被 #if UNITY_EDITOR 排除，不会进入 Player。
    /// </summary>
    public class StationMissionSmokeDriver : MonoBehaviour
    {
        const string ArmedKey = "[C] SmokeArmed";
        const string AutoQuitKey = "[C] SmokeAutoQuit";
        const string ResultPathKey = "[C] SmokeResultPath";

        /// <summary>是否启动测试（进入 Play 会触发域重载，静态字段会清零，所以放 SessionState）</summary>
        public static bool Armed
        {
            get { return UnityEditor.SessionState.GetBool(ArmedKey, false); }
            set { UnityEditor.SessionState.SetBool(ArmedKey, value); }
        }

        public static bool AutoQuit
        {
            get { return UnityEditor.SessionState.GetBool(AutoQuitKey, false); }
            set { UnityEditor.SessionState.SetBool(AutoQuitKey, value); }
        }

        public static bool Finished;
        public static string Report = "";

        readonly StringBuilder _log = new StringBuilder();
        int _fail;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Armed) return;
            var go = new GameObject("[C] SmokeDriver");
            DontDestroyOnLoad(go);
            go.AddComponent<StationMissionSmokeDriver>();
        }

        IEnumerator Start()
        {
            StartCoroutine(Watchdog(120f));
            yield return null;
            Debug.Log("[C][SMOKE] 开始两轮联调冒烟测试");
            yield return RunAll();
            Finished = true;
        }

        /// <summary>兜底：异常卡住时也要出结果，别让批处理挂在 Play 里</summary>
        IEnumerator Watchdog(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (!Finished)
            {
                _fail++;
                _log.AppendLine("FAIL  冒烟测试超时 " + seconds + " 秒未完成");
                Publish(Done());
            }
        }

        void Assert(bool cond, string what)
        {
            if (cond) _log.AppendLine("PASS  " + what);
            else { _fail++; _log.AppendLine("FAIL  " + what); }
        }

        IEnumerator RunAll()
        {
            yield return new WaitForSeconds(0.5f);

            var m = StationMissionManager.Instance;
            if (m == null) { _fail++; _log.AppendLine("FAIL  场景里没有 StationMissionManager 实例"); Publish(Done()); yield break; }
            Assert(m.shutters != null && m.shutters.Length == 2, "遮光板引用已序列化（2 块）");
            if (m.shutters == null || m.shutters.Length < 2) { Publish(Done()); yield break; }
            AssertShutterRefs(m);
            yield return AssertMouseRaycast(m);

            Vector3[] closedPos = new Vector3[2];
            Vector3[] closedScale = new Vector3[2];
            for (int i = 0; i < 2; i++)
            {
                closedPos[i] = m.shutters[i].board.position;
                closedScale[i] = m.shutters[i].board.localScale;
            }

            // ---------------- 第 1 轮：能源留到最后修（P2 回归用例）
            m.StartMission();
            yield return null;
            m.CompleteLifeRepair();
            m.CompleteBioRepair();
            yield return null;
            m.CompletePowerRepair();
            yield return null;

            Assert(m.IsPowerFixed && m.IsLifeFixed && m.IsBioFixed, "第一轮三站均记为已修复");
            AssertLightsNormal(m, "第一轮：能源是最后一站，舱灯仍变冷白");
            // 直接断言协程状态，不能用 “|| true” 这种恒真表达式
            Assert(m.IsWindowOpening, "第一轮：全部修复后开窗协程已启动");

            yield return new WaitForSeconds(m.shutterDelay + m.shutterDuration + 1.2f);
            AssertShuttersOpen(m, "第一轮");
            Assert(m.resultPanel != null && m.resultPanel.activeSelf, "第一轮：结算面板已弹出");

            // ---------------- 重置
            m.RestartMission();
            yield return null;
            Assert(m.FixedCount == 0, "重置：三站进度清零");
            Assert(m.ElapsedSeconds < 0.01f, "重置：计时清零");
            AssertLightsAlarm(m, "重置：舱灯回到红光警报");
            AssertShuttersClosed(m, closedPos, closedScale, "重置");
            Assert(m.resultPanel != null && !m.resultPanel.activeSelf, "重置：结算面板已隐藏");

            // ---------------- 第 2 轮：正常顺序（能源最先）
            m.StartMission();
            yield return null;
            m.CompletePowerRepair();
            yield return null;
            AssertLightsNormal(m, "第二轮：能源先修，舱灯变冷白");
            m.CompleteLifeRepair();
            m.CompleteBioRepair();
            yield return new WaitForSeconds(m.shutterDelay + m.shutterDuration + 1.2f);
            AssertShuttersOpen(m, "第二轮");

            m.RestartMission();
            yield return null;
            AssertShuttersClosed(m, closedPos, closedScale, "第三轮重置");

            Publish(Done());
            yield return new WaitForSeconds(0.2f);
        }

        string Done()
        {
            var sb = new StringBuilder();
            sb.AppendLine("===== 成员 C 两轮联调冒烟 =====");
            sb.Append(_log);
            sb.AppendLine(_fail == 0 ? "结论：全部通过 ✔" : "结论：" + _fail + " 项失败");
            return sb.ToString();
        }

        /// <summary>结果落盘 / 打印，批处理时退出编辑器</summary>
        static void Publish(string report)
        {
            Finished = true;
            Report = report;
            Debug.Log("[C][SMOKE] " + report);

            string path = UnityEditor.SessionState.GetString(ResultPathKey, "");
            if (!string.IsNullOrEmpty(path))
            {
                try { System.IO.File.WriteAllText(path, report, new System.Text.UTF8Encoding(false)); }
                catch (System.Exception e) { Debug.LogWarning("[C][SMOKE] 写结果失败：" + e.Message); }
            }

            if (AutoQuit)
            {
                bool fail = report.Contains("FAIL");
                Debug.Log("[C][SMOKE] 批处理收尾，退出码 " + (fail ? 1 : 0));
                UnityEditor.EditorApplication.Exit(fail ? 1 : 0);
            }
        }

        // ------------------------------------------------------------------ 断言工具
        void AssertShutterRefs(StationMissionManager m)
        {
            for (int i = 0; i < m.shutters.Length; i++)
            {
                var s = m.shutters[i];
                Assert(s != null && s.board != null && s.closedMarker != null && s.openMarker != null,
                       "遮光板 " + (s == null ? "#" + i : s.label) + "：board / Closed / Open 均已绑定");
            }
            Assert(m.shutters[0].board != null && m.shutters[0].board.name.Contains("Top"),
                   "上遮光板板件 = Window_Shutter_Top 本身");
        }

        /// <summary>
        /// 用 EventSystem 走一遍和鼠标完全相同的射线路径，验证「开始巡检」按钮确实能被点中。
        /// 这比只看组件是否挂载更可信：GraphicRaycaster + 画布朝向 + 相机都参与其中。
        /// </summary>
        IEnumerator AssertMouseRaycast(StationMissionManager m)
        {
            yield return null;   // 等 EventSystem / Canvas 完成初始化

            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) { Assert(false, "鼠标射线：场景没有 EventSystem"); yield break; }

            var btn = GameObject.Find("Btn_Start");
            if (btn == null) { Assert(false, "鼠标射线：找不到 Btn_Start"); yield break; }

            var cam = Camera.main;
            if (cam == null) { Assert(false, "鼠标射线：没有 Main Camera"); yield break; }

            var rt = btn.GetComponent<RectTransform>();
            Vector3 worldCenter = rt != null ? rt.TransformPoint(rt.rect.center) : btn.transform.position;
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(cam, worldCenter);

            var ped = new UnityEngine.EventSystems.PointerEventData(es) { position = screen };
            var results = new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(ped, results);

            bool hitStart = false;
            for (int i = 0; i < results.Count; i++)
            {
                var go = results[i].gameObject;
                if (go == null) continue;
                if (go.name == "Btn_Start" || (go.transform.parent != null && go.transform.parent.name == "Btn_Start"))
                    hitStart = true;
            }
            Assert(hitStart, "鼠标射线命中「开始巡检」按钮（screen=" + screen.x.ToString("F0") + "," +
                             screen.y.ToString("F0") + "，命中 " + results.Count + " 个 Graphic）");

            // XR 侧：射线组件必须在且启用（真手柄命中需真机，这里只保证配置就位）
            var xr = m.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
            Assert(xr != null && xr.enabled, "XR 射线组件 TrackedDeviceGraphicRaycaster 就位并启用");
        }

        void AssertLightsNormal(StationMissionManager m, string what)
        {
            bool all = m.cabinLights != null && m.cabinLights.Count > 0;
            foreach (var l in m.cabinLights)
                if (l == null || ColorDistance(l.color, m.normalColor) > 0.08f) all = false;
            Assert(all, what);
        }

        void AssertLightsAlarm(StationMissionManager m, string what)
        {
            bool all = m.cabinLights != null && m.cabinLights.Count > 0;
            foreach (var l in m.cabinLights)
                if (l == null || ColorDistance(l.color, m.alarmColor) > 0.08f) all = false;
            Assert(all, what);
        }

        /// <summary>动画结束后：板件必须落在 Open 标记上，缩放比例按实际 collapseAxis 核对</summary>
        void AssertShuttersOpen(StationMissionManager m, string tag)
        {
            for (int i = 0; i < m.shutters.Length; i++)
            {
                var s = m.shutters[i];
                Vector3 target = s.openMarker.position;
                float dist = Vector3.Distance(s.board.position, target);
                Assert(dist <= 0.05f, tag + "：" + s.label + " 已到达 Open 标记（偏差 " + dist.ToString("F3") + " 米）");

                int axis = Mathf.Clamp(s.collapseAxis, 0, 2);
                float expected = s.initialLocalScale[axis] * m.shutterClosedHeightRatio;
                float actual = s.board.localScale[axis];
                Assert(Mathf.Abs(actual - expected) <= 0.02f * Mathf.Max(0.01f, expected) + 0.005f,
                       tag + "：" + s.label + " 沿 " + "XYZ"[axis] + " 轴收到 " +
                       (m.shutterClosedHeightRatio * 100f).ToString("F0") + "%（" + actual.ToString("F3") + "）");

                Assert(m.HasReachedOpenMarker(i), tag + "：" + s.label + " HasReachedOpenMarker() 为真");
            }
        }

        void AssertShuttersClosed(StationMissionManager m, Vector3[] closedPos, Vector3[] closedScale, string tag)
        {
            for (int i = 0; i < m.shutters.Length; i++)
            {
                var s = m.shutters[i];
                bool posOk = Vector3.Distance(s.board.position, closedPos[i]) < 0.005f;
                bool scaleOk = Vector3.Distance(s.board.localScale, closedScale[i]) < 0.005f;
                Assert(posOk && scaleOk, tag + "：" + s.label + " 回到闭合位置与原始高度");
            }
        }

        static float ColorDistance(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        }
    }
}
#endif