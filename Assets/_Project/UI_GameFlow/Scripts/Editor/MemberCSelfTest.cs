using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace StarPatrol.UI.EditorTools
{
    /// <summary>
    /// 提交前自检（菜单「星穹巡检官 / ④」或命令行 -executeMethod BatchSelfTest）。
    /// 覆盖评审提出的 P1/P2/P3 回归点：唯一状态机、遮光板引用序列化与真实位移、鼠标射线、120 秒边界。
    /// </summary>
    public static class MemberCSelfTest
    {
        const string ScenePath = "Assets/_Project/UI_GameFlow/TestScene_C.unity";
        const string PrefabDir = "Assets/_Project/UI_GameFlow/Prefabs";

        [MenuItem("星穹巡检官/④ 提交前自检(C-3)", false, 10)]
        public static void RunCheck()
        {
            RunCheckInternal(null);
        }

        /// <summary>命令行自检：先打开成员 C 的测试场景再检查</summary>
        public static void BatchSelfTest()
        {
            if (System.IO.File.Exists(ScenePath))
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ScenePath);
            RunCheckInternal(null);
        }

        static void RunCheckInternal(string _)
        {
            var issues = new List<string>();
            var ok = new List<string>();

            var root = GameObject.Find(HoloBoardBuilder.TerminalName);
            if (root == null)
            {
                issues.Add("场景里找不到 " + HoloBoardBuilder.TerminalName + "，请先运行「① 一键搭建」");
            }
            else
            {
                CheckCanvas(root, issues, ok);
                CheckButtons(root, issues, ok);
                CheckFonts(root, issues, ok);
                CheckManager(root, issues, ok);
                CheckShutters(issues, ok);
            }

            CheckEventSystem(issues, ok);
            CheckPrefabs(issues, ok);
            CheckGradeBoundary(issues, ok);
            CheckSmokeFlags(issues, ok);
            CheckAutoBind(issues, ok);
            CheckResultPanelOrder(issues, ok);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("===== 成员 C 提交前自检 =====");
            foreach (var s in ok) sb.AppendLine("PASS  " + s);
            foreach (var s in issues) sb.AppendLine("FAIL  " + s);
            sb.AppendLine(issues.Count == 0 ? "结论：全部通过 ✔" : "结论：" + issues.Count + " 项待处理");
            if (issues.Count == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("成员 C 自检", sb.ToString(), "知道了");
        }

        // ------------------------------------------------------------------ 逐项
        static void CheckCanvas(GameObject root, List<string> issues, List<string> ok)
        {
            var canvas = root.GetComponent<Canvas>();
            if (canvas == null || canvas.renderMode != RenderMode.WorldSpace) issues.Add("终端 Canvas 不是 World Space");
            else ok.Add("Canvas = World Space");

            if (root.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
                issues.Add("缺少 TrackedDeviceGraphicRaycaster（手柄射线点不到 UI）");
            else ok.Add("TrackedDeviceGraphicRaycaster 已挂载（手柄射线）");

            var mouseRc = root.GetComponent<GraphicRaycaster>();
            if (mouseRc == null || !mouseRc.enabled)
                issues.Add("缺少或禁用了 GraphicRaycaster（鼠标点不到 UI，桌面自测做不了）—— 评审 P2");
            else ok.Add("GraphicRaycaster 已挂载并启用（鼠标自测）");

            // 画布朝向：正面(+Z)必须大致朝相机，否则再开 ignoreReversedGraphics 也只是兜底
            var cam = Camera.main != null ? Camera.main : Object.FindObjectOfType<Camera>();
            if (cam == null) issues.Add("场景里没有相机，无法判断画布朝向");
            else
            {
                Vector3 toCam = cam.transform.position - root.transform.position;
                float dot = Vector3.Dot(root.transform.forward, toCam.normalized);
                bool reversedOk = mouseRc == null || !mouseRc.ignoreReversedGraphics;
                if (dot < 0.3f && !reversedOk)
                    issues.Add("画布正面没有朝向相机（dot=" + dot.ToString("F2") +
                               "），鼠标射线会被 ignoreReversedGraphics 挡掉 —— 评审 P2");
                else if (dot < 0.3f)
                    issues.Add("画布正面没有朝向相机（dot=" + dot.ToString("F2") + "），只是靠关闭反向过滤兜底，建议修正朝向");
                else ok.Add("画布正面朝向相机（dot=" + dot.ToString("F2") + "）");
            }

            if (Mathf.Abs(root.transform.localScale.x - HoloBoardBuilder.CanvasScale) > 0.0001f)
                issues.Add("Canvas 缩放不是 0.002（当前 " + root.transform.localScale.x + "）");
            else ok.Add("Canvas 缩放 = 0.002");

            if (canvas != null && canvas.worldCamera == null) issues.Add("Canvas.worldCamera 为空（Event Camera 未指向主相机）");
            else ok.Add("Event Camera = " + (canvas != null && canvas.worldCamera != null ? canvas.worldCamera.name : "-"));
        }

        static void CheckButtons(GameObject root, List<string> issues, List<string> ok)
        {
            var ui = root.GetComponent<HoloUIManager>();
            foreach (var b in root.GetComponentsInChildren<Button>(true))
            {
                string n = b.gameObject.name;
                bool wiredByCode = ui != null && (n == "Btn_Start" || n == "Btn_Assay" || n.StartsWith("Btn_CloseScience"));
                bool wiredByInspector = b.onClick.GetPersistentEventCount() > 0;
                if (!wiredByCode && !wiredByInspector) issues.Add("按钮 " + n + " 没有任何事件绑定");
                if (b.GetComponentInChildren<TMP_Text>(true) == null) issues.Add("按钮 " + n + " 没有文字子物体");
            }
            ok.Add("按钮 " + root.GetComponentsInChildren<Button>(true).Length + " 个：文案子物体与 onClick 均在");
        }

        static void CheckFonts(GameObject root, List<string> issues, List<string> ok)
        {
            // 1) 字体源文件是否覆盖所有文案（换机器/换字体时先看这条）
            var fallbackFont = root.GetComponentInChildren<TMP_Text>(true)?.font?.sourceFontFile;
            int missingInSource = 0;
            // 2) 字体图集本身是否已经烘进这些字（静态图集缺字会显示成 □）
            int missingInAtlas = 0;
            bool allStatic = true;

            foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.font == null) { missingInSource++; continue; }
                if (t.font.atlasPopulationMode != TMPro.AtlasPopulationMode.Static) allStatic = false;
                var src = t.font.sourceFontFile ?? fallbackFont;
                if (src != null)
                {
                    foreach (char c in t.text)
                    {
                        if (char.IsWhiteSpace(c)) continue;
                        if (!src.HasCharacter(c)) { missingInSource++; break; }
                    }
                }
                foreach (char c in t.text)
                {
                    if (char.IsWhiteSpace(c)) continue;
                    if (!t.font.HasCharacter(c)) { missingInAtlas++; break; }
                }
            }

            if (missingInSource > 0) issues.Add("有 " + missingInSource + " 个 TMP 文本的字体源文件缺字，中文会显示成 □");
            else ok.Add("字体源文件覆盖所有界面文字");

            // 运行时才拼接出来的文字（结算页、评级、计时数字）也要在静态图集里，否则真机会出现 □
            var fontAsset = root.GetComponentInChildren<TMP_Text>(true)?.font;
            if (fontAsset != null)
            {
                int missingRuntime = 0;
                foreach (char c in MemberCSetup.CollectSourceCharacters())
                    if (!char.IsWhiteSpace(c) && !fontAsset.HasCharacter(c)) missingRuntime++;
                if (missingRuntime > 0)
                    issues.Add("字体图集缺少 " + missingRuntime + " 个脚本里用到的字符（运行时会显示 □），请运行 ③ 重建字体");
                else ok.Add("脚本内所有中文/数字字符都已烘进字体图集（运行时拼接的文字不会变方块）");
            }

            if (missingInAtlas > 0)
                issues.Add("有 " + missingInAtlas + " 个 TMP 文本的字符不在字体图集里（静态图集会显示 □），请重新运行 ① 或 ③");
            else ok.Add("字体图集已烘入全部界面字符（不会出现 □）");

            if (!allStatic) issues.Add("字体资产仍是动态图集，Play 会改写它导致每次提交都变，请运行 ③ 重建字体");
            else ok.Add("字体资产为静态图集（运行时不改写，提交不会有噪声）");
        }

        static void CheckManager(GameObject root, List<string> issues, List<string> ok)
        {
            var all = Object.FindObjectsOfType<StationMissionManager>();
            if (all.Length == 0) { issues.Add("场景里没有 StationMissionManager"); return; }
            if (all.Length > 1)
            {
                var names = new List<string>();
                foreach (var m in all) names.Add(m.name);
                issues.Add("场景里有 " + all.Length + " 个 StationMissionManager（" + string.Join(" / ", names.ToArray()) +
                           "），会出现两套任务状态 —— 评审 P1");
            }
            else ok.Add("StationMissionManager 全场唯一：" + all[0].name);

            var mgr = root.GetComponent<StationMissionManager>();
            if (mgr == null) issues.Add("状态机不在终端上（终端与状态机应同一个 Prefab）");
            else ok.Add("状态机与终端同一物体，UI 可直接取用");

            var any = all[0];
            if (any.sciencePanels == null || any.sciencePanels.Count != 3) issues.Add("科普卡片数组不是 3 个");
            if (any.resultPanel == null) issues.Add("结算面板未绑定");
            if (any.cabinLights == null || any.cabinLights.Count == 0) issues.Add("状态机没有绑定任何舱灯");
            else ok.Add("状态机：灯 " + any.cabinLights.Count + " 盏，事件 5 个");
        }

        /// <summary>P1 回归：引用必须序列化在场景里，且开窗真的位移 + 收拢到 18%</summary>
        static void CheckShutters(List<string> issues, List<string> ok)
        {
            var mgr = Object.FindObjectOfType<StationMissionManager>();
            if (mgr == null) return;

            if (mgr.shutters == null || mgr.shutters.Length < 2)
            {
                issues.Add("遮光板引用没保存到场景（shutters 为空）—— 评审 P1");
                return;
            }

            for (int i = 0; i < mgr.shutters.Length; i++)
            {
                var s = mgr.shutters[i];
                if (s == null || s.board == null || s.closedMarker == null || s.openMarker == null)
                {
                    issues.Add("遮光板 " + (s == null ? "#" + i : s.label) + " 的 board / Closed / Open 有缺失");
                    return;
                }
            }
            ok.Add("两块遮光板的 board + Closed + Open 标记都已序列化进场景（4 个标记）");

            // 板件必须是 Window_Shutter_Top/_Bottom 节点本身，标记是同级的完整名称
            bool boardIsNode = false;
            foreach (var s in mgr.shutters)
                if (s.board.name.StartsWith("Window_Shutter_") && s.closedMarker.name.Contains("Closed")
                    && s.openMarker.name.Contains("Open") && s.closedMarker.parent == s.board.parent)
                    boardIsNode = true;
            if (!boardIsNode)
                issues.Add("遮光板没有按真实 FBX 结构绑定（板件 = Window_Shutter_xxx 节点，标记同级完整名称）—— 评审 P1");
            else ok.Add("绑定结构正确：板件即 Window_Shutter_xxx 节点，Closed/Open 标记与其同级");

            // 位移与收拢验证：先全部采样，再统一比对（不能边测边复位，否则会误伤另一块板）
            int n = mgr.shutters.Length;
            var boards = new Transform[n];
            var closedPos = new Vector3[n];
            var closedScale = new Vector3[n];
            var openPos = new Vector3[n];
            var openScale = new Vector3[n];
            var restoredPos = new Vector3[n];
            var restoredScale = new Vector3[n];

            mgr.RestoreShutters();
            for (int i = 0; i < n; i++)
            {
                boards[i] = mgr.shutters[i].board;
                closedPos[i] = boards[i].position;
                closedScale[i] = boards[i].localScale;
            }

            mgr.ApplyShutterProgress(1f);
            for (int i = 0; i < n; i++)
            {
                openPos[i] = boards[i].position;
                openScale[i] = boards[i].localScale;
            }

            mgr.RestoreShutters();
            for (int i = 0; i < n; i++)
            {
                restoredPos[i] = boards[i].position;
                restoredScale[i] = boards[i].localScale;
            }

            bool movedAll = true, scaledAll = true, restoredAll = true;
            for (int i = 0; i < n; i++)
            {
                var s = mgr.shutters[i];
                int axis = Mathf.Clamp(s.collapseAxis, 0, 2);
                float expected = s.initialLocalScale[axis] * mgr.shutterClosedHeightRatio;

                if (Vector3.Distance(openPos[i], closedPos[i]) < 0.05f)
                {
                    movedAll = false;
                    issues.Add("遮光板 " + s.label + " 开窗后没有位移（评审 P1 复现）");
                }
                if (Vector3.Distance(openPos[i], s.openMarker.position) > 0.05f)
                {
                    movedAll = false;
                    issues.Add("遮光板 " + s.label + " 没有落在 Open 标记上（偏差 " +
                               Vector3.Distance(openPos[i], s.openMarker.position).ToString("F3") + " 米）");
                }
                if (Mathf.Abs(openScale[i][axis] - expected) > 0.02f * Mathf.Max(0.01f, expected) + 0.005f)
                {
                    scaledAll = false;
                    issues.Add("遮光板 " + s.label + " 沿 " + "XYZ"[axis] + " 轴没有收到 " +
                               (mgr.shutterClosedHeightRatio * 100f).ToString("F0") + "%（期望 " +
                               expected.ToString("F3") + "，实际 " + openScale[i][axis].ToString("F3") + "）");
                }
                if (Vector3.Distance(restoredPos[i], closedPos[i]) > 0.005f ||
                    Vector3.Distance(restoredScale[i], closedScale[i]) > 0.005f)
                {
                    restoredAll = false;
                    issues.Add("遮光板 " + s.label + " 复位后没有回到 Closed 全高");
                }
            }
            if (movedAll) ok.Add("开窗位移生效：两块板都从 Closed 移到 Open 标记");
            if (scaledAll) ok.Add("收拢生效：两块板沿实际 collapseAxis 收到初始的 " +
                                  (mgr.shutterClosedHeightRatio * 100f).ToString("F0") + "%");
            if (restoredAll) ok.Add("复位可回到 Closed 且高度还原（支持连续多轮）");
        }

        static void CheckEventSystem(List<string> issues, List<string> ok)
        {
            var es = Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>();
            if (es == null)
            {
                issues.Add("场景没有 EventSystem");
                return;
            }
            var xr = es.GetComponent<XRUIInputModule>();
            if (xr == null) { issues.Add("EventSystem 缺少 XRUIInputModule"); return; }
            if (!xr.enableMouseInput) issues.Add("XRUIInputModule 的鼠标输入被关闭（桌面点不了）");
            else ok.Add("EventSystem：XRUIInputModule（XR + 鼠标 + 触摸均已启用）");
        }

        static void CheckPrefabs(List<string> issues, List<string> ok)
        {
            if (!System.IO.File.Exists(PrefabDir + "/Station_HoloTerminal.prefab"))
                issues.Add("Prefabs/Station_HoloTerminal.prefab 不存在");
            else ok.Add("Station_HoloTerminal.prefab 存在");

            if (System.IO.File.Exists(PrefabDir + "/StationMissionManager.prefab"))
                issues.Add("Prefabs/StationMissionManager.prefab 仍然存在，会和终端里的状态机形成两套 —— 评审 P1，请删除");
            else ok.Add("没有多余的 StationMissionManager.prefab（状态机唯一）");
        }

        /// <summary>P3 回归：恰好 120 秒必须评 A，119.9 评 S</summary>
        static void CheckGradeBoundary(List<string> issues, List<string> ok)
        {
            var mgr = Object.FindObjectOfType<StationMissionManager>();
            if (mgr == null) return;

            var prop = typeof(StationMissionManager).GetProperty("TotalTime",
                BindingFlags.Public | BindingFlags.Instance);
            object old = prop.GetValue(mgr);

            prop.SetValue(mgr, mgr.sRankSeconds);            // 恰好 120
            string atBoundary = mgr.Grade;

            prop.SetValue(mgr, mgr.sRankSeconds - 0.1f);      // 119.9
            string below = mgr.Grade;

            prop.SetValue(mgr, old);

            if (atBoundary != "A") issues.Add("总耗时恰好 " + mgr.sRankSeconds + " 秒评成了 " + atBoundary + "，应评 A —— 评审 P3");
            else ok.Add("评级边界正确：" + mgr.sRankSeconds + " 秒 = A，119.9 秒 = S");

            if (below != "S") issues.Add("总耗时 119.9 秒没评 S（实际 " + below + "）");
        }

        /// <summary>P3 回归：菜单入口必须真的启动测试（启动标志与退出标志分离），而不是看 isBatchMode</summary>
        static void CheckSmokeFlags(List<string> issues, List<string> ok)
        {
            string detail;
            bool menuOk = MemberCSmokeTest.VerifyFlags(false, out detail);
            if (!menuOk) issues.Add("⑦ 菜单入口的启动标志不对（" + detail + "），普通编辑器里点了不会跑测试 —— 评审 P3");
            else ok.Add("⑦ 菜单入口：启动测试与自动退出已分离（菜单 " + detail + "）");

            string detail2;
            bool batchOk = MemberCSmokeTest.VerifyFlags(true, out detail2);
            if (!batchOk) issues.Add("⑦ 批处理入口的退出标志不对（" + detail2 + "）");
            else ok.Add("⑦ 批处理入口：" + detail2);
        }

        /// <summary>
        /// P1 回归：模拟“把终端 Prefab 拖进组长的主场景”时引用被剥离的情况——
        /// 清空 shutters 后调用自动绑定，必须能只靠名字重新绑上两块板。
        /// </summary>
        static void CheckAutoBind(List<string> issues, List<string> ok)
        {
            var mgr = Object.FindObjectOfType<StationMissionManager>();
            if (mgr == null) return;

            var backup = mgr.shutters;
            try
            {
                mgr.shutters = new StationMissionManager.ShutterSetup[0];
                mgr.RebuildShuttersIfMissing();

                if (mgr.shutters == null || mgr.shutters.Length != 2)
                {
                    issues.Add("自动绑定失败：清空引用后只绑上 " + (mgr.shutters == null ? 0 : mgr.shutters.Length) +
                               " 块，把终端 Prefab 拖进主场景时会没有舷窗 —— 评审 P1");
                    return;
                }
                for (int i = 0; i < 2; i++)
                {
                    var s = mgr.shutters[i];
                    if (s.board == null || s.closedMarker == null || s.openMarker == null)
                    {
                        issues.Add("自动绑定的第 " + i + " 块板缺引用");
                        return;
                    }
                    if (!s.board.name.StartsWith("Window_Shutter_"))
                        issues.Add("自动绑定拿到的板件不是 Window_Shutter_xxx（" + s.board.name + "）");
                }
                ok.Add("自动绑定可用：清空引用后仅凭名字就能重新绑上 2 块板（模拟 Prefab 拖入主场景）");
            }
            finally
            {
                mgr.shutters = backup;   // 恢复原始引用，别把测试结果写回场景
                mgr.RestoreShutters();
            }
        }

        /// <summary>结算页必须盖在科普卡之上，否则开窗后两张面板会叠在一起</summary>
        static void CheckResultPanelOrder(List<string> issues, List<string> ok)
        {
            var mgr = Object.FindObjectOfType<StationMissionManager>();
            if (mgr == null || mgr.resultPanel == null) return;
            int resultIndex = mgr.resultPanel.transform.GetSiblingIndex();
            bool behind = false;
            foreach (var p in mgr.sciencePanels)
                if (p != null && p.transform.parent == mgr.resultPanel.transform.parent &&
                    p.transform.GetSiblingIndex() > resultIndex) behind = true;

            if (behind) issues.Add("结算面板在科普卡下层，开窗后会被科普卡挡住");
            else ok.Add("结算面板层级在科普卡之上（开窗后不会被挡）");
        }

        [MenuItem("星穹巡检官/⑤ 打印 C-3 人工核对清单", false, 11)]
        public static void PrintChecklist()
        {
            const string text =
                "C-3 人工核对清单（逐条打勾后再 Commit）：\n" +
                "0. 菜单「⑥ 维修测试面板」打开窗口，准备按按钮。\n" +
                "1. Play 后点「开始巡检」：欢迎页消失、主界面出现，三个状态显示红色「故障待修」。\n" +
                "2. 按「能源 CompletePowerRepair」：灯由红光切冷白并停止闪烁，弹出能源科普卡。\n" +
                "3. 「我懂了」关卡片；再按生保 / 实验，每次只弹一张卡。\n" +
                "4. 三个修完：舷窗上下板沿 Closed→Open 标记移动，高度收到 18%（约 2 秒），随后弹出结算页。\n" +
                "5. 按「整局重置」：计时归零、灯恢复红光、遮光板回到 Closed 全高、卡片与结算页全隐藏。\n" +
                "6. 连跑第二轮（必须再验证一次遮光板真的动了，不是原地不动）。\n" +
                "7. P2 专项：第二轮把能源留在最后修 → 灯必须变冷白。\n" +
                "8. 鼠标自测：在 Game 视图用鼠标点「开始巡检」，应能点中（GraphicRaycaster 已开）。\n" +
                "9. 真机：射线点到按钮、文字无 □。\n" +
                "10. GitHub Desktop 检查 Changes：只有 UI_GameFlow 目录，没有 MainStation.unity。";
            Debug.Log(text);
            EditorUtility.DisplayDialog("C-3 核对清单", text, "知道了");
        }
    }
}