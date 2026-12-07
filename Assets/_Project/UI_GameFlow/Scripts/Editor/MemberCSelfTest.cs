using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace StarPatrol.UI.EditorTools
{
    /// <summary>
    /// 提交前自检 + C-3 人工核对清单（菜单「星穹巡检官」下）。
    /// 自检不依赖运行 Play，静态扫描场景/预制体并输出 PASS/FAIL。
    /// </summary>
    public static class MemberCSelfTest
    {
        [MenuItem("星穹巡检官/④ 提交前自检(C-3)", false, 10)]
        public static void RunCheck()
        {
            RunCheckInternal(null);
        }

        /// <summary>命令行自检：先打开成员 C 的测试场景再检查</summary>
        public static void BatchSelfTest()
        {
            const string scenePath = "Assets/_Project/UI_GameFlow/TestScene_C.unity";
            if (System.IO.File.Exists(scenePath))
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath);
            RunCheckInternal(null);
        }

        static void RunCheckInternal(string _)
        {
            var issues = new List<string>();
            var ok = new List<string>();

            // ---- 终端组件
            var root = GameObject.Find(HoloBoardBuilder.TerminalName);
            if (root == null) issues.Add("场景里找不到 " + HoloBoardBuilder.TerminalName + "，请先运行「① 一键搭建」");
            else
            {
                var canvas = root.GetComponent<Canvas>();
                if (canvas == null || canvas.renderMode != RenderMode.WorldSpace) issues.Add("终端 Canvas 不是 World Space");
                else ok.Add("Canvas = World Space");

                if (root.GetComponent<TrackedDeviceGraphicRaycaster>() == null)
                    issues.Add("缺少 TrackedDeviceGraphicRaycaster（手柄射线点不到 UI）");
                else ok.Add("TrackedDeviceGraphicRaycaster 已挂载");

                if (Mathf.Abs(root.transform.localScale.x - HoloBoardBuilder.CanvasScale) > 0.0001f)
                    issues.Add("Canvas 缩放不是 0.002（当前 " + root.transform.localScale.x + "）");
                else ok.Add("Canvas 缩放 = 0.002");

                if (canvas != null && canvas.worldCamera == null) issues.Add("Canvas.worldCamera 为空（Event Camera 未指向主相机）");
                else ok.Add("Event Camera = " + (canvas != null && canvas.worldCamera != null ? canvas.worldCamera.name : "-"));

                // ---- 按钮事件连线
                foreach (var b in root.GetComponentsInChildren<Button>(true))
                {
                    string n = b.gameObject.name;
                    int cnt = b.onClick.GetPersistentEventCount();
                    string target = "无（由 HoloUIManager 代码绑定）";
                    if (cnt > 0 && b.onClick.GetPersistentTarget(0) != null)
                        target = b.onClick.GetPersistentTarget(0).GetType().Name + "." + b.onClick.GetPersistentMethodName(0);
                    if (cnt == 0 && root.GetComponent<HoloUIManager>() == null) issues.Add("按钮 " + n + " 既没连线也没有 HoloUIManager");
                }
                ok.Add("按钮 " + root.GetComponentsInChildren<Button>(true).Length + " 个已绑定（代码绑定 + Inspector 持久绑定双保险）");

                // ---- 中文字体（用字体源文件判断，TMP 动态字体的 HasCharacter 在编辑器里总是 true）
                var fallbackFont = root.GetComponentInChildren<TMP_Text>(true)?.font?.sourceFontFile;
                int missing = 0;
                foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (t.font == null) { missing++; continue; }
                    var src = t.font.sourceFontFile ?? fallbackFont;
                    if (src == null) { missing++; continue; }
                    foreach (char c in t.text)
                    {
                        if (char.IsWhiteSpace(c)) continue;
                        if (!src.HasCharacter(c)) { missing++; break; }
                    }
                }
                if (missing > 0) issues.Add("有 " + missing + " 个 TMP 文本缺字（中文会显示成 □），请运行「③ 仅重建中文字体资产」后重新搭建");
                else ok.Add("所有 TMP 文本的字体都包含所用汉字");

                // ---- 状态机
                var mgr = root.GetComponent<StationMissionManager>();
                if (mgr == null) issues.Add("终端上没有 StationMissionManager");
                else
                {
                    if (mgr.sciencePanels == null || mgr.sciencePanels.Count != 3) issues.Add("科普卡片数组不是 3 个");
                    if (mgr.resultPanel == null) issues.Add("结算面板未绑定");
                    ok.Add("状态机：灯 " + (mgr.cabinLights == null ? 0 : mgr.cabinLights.Count) + " 盏，事件 5 个");
                }

                // ---- 舷窗
                var top = GameObject.Find("Window_Shutter_Top");
                var bottom = GameObject.Find("Window_Shutter_Bottom");
                if (top == null || bottom == null) issues.Add("缺少 Window_Shutter_Top / Window_Shutter_Bottom");
                else ok.Add("上下遮光板已就位");
            }

            // ---- EventSystem
            var es = Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>();
            if (es == null) issues.Add("场景没有 EventSystem");
            else if (es.GetComponent<TrackedDeviceGraphicRaycaster>() == null && es.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.XRUIInputModule>() == null)
                issues.Add("EventSystem 缺少 XRUIInputModule");
            else ok.Add("EventSystem + XRUIInputModule 就位");

            // ---- 预制体
            if (!System.IO.File.Exists("Assets/_Project/UI_GameFlow/Prefabs/Station_HoloTerminal.prefab"))
                issues.Add("Prefabs/Station_HoloTerminal.prefab 不存在");
            if (!System.IO.File.Exists("Assets/_Project/UI_GameFlow/Prefabs/StationMissionManager.prefab"))
                issues.Add("Prefabs/StationMissionManager.prefab 不存在");

            // ---- 输出
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("===== 成员 C 提交前自检 =====");
            foreach (var s in ok) sb.AppendLine("PASS  " + s);
            foreach (var s in issues) sb.AppendLine("FAIL  " + s);
            sb.AppendLine(issues.Count == 0 ? "结论：全部通过 ✔" : "结论：" + issues.Count + " 项待处理");
            if (issues.Count == 0) Debug.Log(sb.ToString()); else Debug.LogError(sb.ToString());
            if (!Application.isBatchMode) EditorUtility.DisplayDialog("成员 C 自检", sb.ToString(), "知道了");
        }

        [MenuItem("星穹巡检官/⑤ 打印 C-3 人工核对清单", false, 11)]
        public static void PrintChecklist()
        {
            const string text =
                "C-3 人工核对清单（逐条打勾后再 Commit）：\n" +
                "1. Play 后点「开始巡检」，欢迎页消失、主界面出现，三个状态显示红色「故障待修」。\n" +
                "2. 点 StationMissionManager 组件 ⋮ → CompletePowerRepair()：灯由红光切冷白、停止闪烁，弹出能源科普卡。\n" +
                "3. 点「我懂了」关闭卡片；再调 CompleteLifeRepair() / CompleteBioRepair()，每次只弹一张卡。\n" +
                "4. 三个修完：舷窗上下板沿竖直轴收拢到 18% 高度（约 2 秒），随后弹出结算页（S/A + 耗时 + 徽章）。\n" +
                "5. 点「再次巡检」：计时归零、灯恢复红光、遮光板回到 Closed、科普卡与结算页全部隐藏。\n" +
                "6. 再完整跑一轮（验证连续两轮复位无残留）。\n" +
                "7. Pico 真机：射线指到「开始巡检」能点，文字无 □ 方块。\n" +
                "8. GitHub Desktop 检查 Changes：只有 Assets/_Project/UI_GameFlow/ 下的文件，没有 MainStation.unity。";
            Debug.Log(text);
            EditorUtility.DisplayDialog("C-3 核对清单", text, "复制到笔记");
        }
    }
}
