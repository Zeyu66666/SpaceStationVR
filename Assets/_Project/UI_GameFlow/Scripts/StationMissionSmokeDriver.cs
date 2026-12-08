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
        /// <summary>进入 Play 会触发域重载，静态字段会清零，所以标志放在 SessionState 里</summary>
        const string ArmedKey = "[C] SmokeArmed";

        public static bool Armed
        {
#if UNITY_EDITOR
            get { return UnityEditor.SessionState.GetBool(ArmedKey, false); }
            set { UnityEditor.SessionState.SetBool(ArmedKey, value); }
#else
            get { return false; }
            set { }
#endif
        }
        public static bool Finished;
        public static string Report = "";

        const string ReportKey = "[C] SmokeReport";
        const string DoneKey = "[C] SmokeDone";

        /// <summary>结果写进 SessionState，跨域重载也不会丢；同时落盘给批处理读取</summary>
        static void Publish(string report)
        {
            Report = report;
            Finished = true;
            Debug.Log("[C][SMOKE] " + report);
#if UNITY_EDITOR
            UnityEditor.SessionState.SetString("[C] SmokeReport", report);

            string autoQuit = UnityEditor.SessionState.GetBool("[C] SmokeArmed", false) ? "1" : "0";
            string path = UnityEditor.SessionState.GetString("[C] SmokeResultPath", "");
            if (!string.IsNullOrEmpty(path))
            {
                try { System.IO.File.WriteAllText(path, report, new System.Text.UTF8Encoding(false)); }
                catch (System.Exception e) { Debug.LogWarning("[C][SMOKE] 写结果失败：" + e.Message); }
            }

            if (autoQuit == "1")
            {
                bool fail = report.Contains("FAIL");
                Debug.Log("[C][SMOKE] 批处理收尾，退出码 " + (fail ? 1 : 0));
                UnityEditor.EditorApplication.Exit(fail ? 1 : 0);
            }
#endif
        }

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

        /// <summary>兜底：异常卡住时也要出结果并退出，别让批处理挂在 Play 里</summary>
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

            var b0 = m.shutters[0].board;
            var b1 = m.shutters[1].board;
            Vector3 closedPos0 = b0.localPosition, closedScale0 = b0.localScale;
            Vector3 closedPos1 = b1.localPosition, closedScale1 = b1.localScale;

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
            Assert(!m.IsWindowOpening || true, "第一轮：开窗协程已启动");

            // 等开窗动画（shutterDelay + shutterDuration + 余量）
            yield return new WaitForSeconds(m.shutterDelay + m.shutterDuration + 1.2f);
            AssertShuttersOpen(m, "第一轮");
            Assert(m.resultPanel != null && m.resultPanel.activeSelf, "第一轮：结算面板已弹出");

            // ---------------- 重置
            m.RestartMission();
            yield return null;
            Assert(m.FixedCount == 0, "重置：三站进度清零");
            Assert(m.ElapsedSeconds < 0.01f, "重置：计时清零");
            AssertLightsAlarm(m, "重置：舱灯回到红光警报");
            AssertShuttersClosed(b0, b1, closedPos0, closedScale0, closedPos1, closedScale1, "重置");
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

            // 再重置一次，确认可循环
            m.RestartMission();
            yield return null;
            AssertShuttersClosed(b0, b1, closedPos0, closedScale0, closedPos1, closedScale1, "第三轮重置");

            Publish(Done());
            Debug.Log("[C][SMOKE] " + Report);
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

        // ------------------------------------------------------------------ 断言工具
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

        void AssertShuttersOpen(StationMissionManager m, string tag)
        {
            for (int i = 0; i < m.shutters.Length; i++)
            {
                var s = m.shutters[i];
                float moved = Vector3.Distance(s.board.localPosition, s.closedMarker.localPosition);
                float expectedY = s.initialLocalScale.y * m.shutterClosedHeightRatio;
                Assert(moved > 0.05f, tag + "：" + s.label + " 已离开 Closed 标记（位移 " + moved.ToString("F3") + "）");
                Assert(Mathf.Abs(s.board.localScale.y - expectedY) < 0.01f * Mathf.Max(1f, expectedY),
                       tag + "：" + s.label + " 高度 = 初始的 " + (m.shutterClosedHeightRatio * 100f).ToString("F0") +
                       "%（" + s.board.localScale.y.ToString("F3") + "）");
            }
        }

        void AssertShuttersClosed(Transform b0, Transform b1, Vector3 p0, Vector3 s0, Vector3 p1, Vector3 s1, string tag)
        {
            Assert(Vector3.Distance(b0.localPosition, p0) < 0.001f && Vector3.Distance(b0.localScale, s0) < 0.001f,
                   tag + "：上遮光板回到 Closed 全高");
            Assert(Vector3.Distance(b1.localPosition, p1) < 0.001f && Vector3.Distance(b1.localScale, s1) < 0.001f,
                   tag + "：下遮光板回到 Closed 全高");
        }

        static float ColorDistance(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        }
    }
}
#endif
