using UnityEditor;
using UnityEngine;

namespace StarPatrol.UI.EditorTools
{
    /// <summary>
    /// 维修测试面板（评审 P2：README 提到的“维修组件菜单”必须有对应入口）。
    /// 用法：菜单「星穹巡检官 / ⑥ 维修测试面板」→ 打开窗口 → Play → 按按钮推进流程。
    /// 等价于在 Inspector 里调 StationMissionManager 的方法，但不用再翻组件菜单。
    /// </summary>
    public class MemberCRepairTestWindow : EditorWindow
    {
        Vector2 _scroll;

        [MenuItem("星穹巡检官/⑥ 维修测试面板", false, 20)]
        public static void Open()
        {
            var w = GetWindow<MemberCRepairTestWindow>("成员C · 维修测试");
            w.minSize = new Vector2(360f, 420f);
            w.Show();
        }

        StationMissionManager FindManager()
        {
            var m = StationMissionManager.Instance;
            if (m == null) m = Object.FindObjectOfType<StationMissionManager>();
            return m;
        }

        void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            var m = FindManager();
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("先点 Unity 顶部的 ▶ Play，再回来按这些按钮。\n（未进入运行模式时无法驱动协程与事件）", MessageType.Warning);
            }
            if (m == null)
            {
                EditorGUILayout.HelpBox("场景里没有 StationMissionManager。\n请先运行「① 一键搭建」或打开 TestScene_C。", MessageType.Error);
                EditorGUILayout.EndScrollView();
                return;
            }

            EditorGUILayout.LabelField("状态机实例", m.name);
            EditorGUILayout.LabelField("唯一实例", StationMissionManager.Instance == m ? "是 ✔" : "否（场景里有多个）");
            EditorGUILayout.LabelField("运行中", m.IsMissionRunning ? "是" : "否");
            EditorGUILayout.LabelField("进度", m.FixedCount + " / 3");
            EditorGUILayout.LabelField("用时", m.ElapsedSeconds.ToString("F1") + " 秒");
            EditorGUILayout.LabelField("舷窗", m.IsWindowOpening ? "开窗动画中" : "已停止");

            EditorGUILayout.Space(8f);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("开始巡检 StartMission", GUILayout.Height(28f))) m.StartMission();
                if (GUILayout.Button("整局重置 RestartMission", GUILayout.Height(28f))) m.RestartMission();
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("逐站完成（顺序可任意，用来复现“能源是最后一站”）", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.enabled = Application.isPlaying;
                if (GUILayout.Button("能源 CompletePowerRepair", GUILayout.Height(30f))) m.CompletePowerRepair();
                if (GUILayout.Button("生保 CompleteLifeRepair", GUILayout.Height(30f))) m.CompleteLifeRepair();
                if (GUILayout.Button("实验 CompleteBioRepair", GUILayout.Height(30f))) m.CompleteBioRepair();
                GUI.enabled = true;
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("快捷组合", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("一键三站全修（触发开窗）", GUILayout.Height(26f)))
                {
                    m.StartMission();
                    m.CompleteLifeRepair();
                    m.CompleteBioRepair();
                    m.CompletePowerRepair();
                }
                if (GUILayout.Button("能源最后修（P2 回归用例）", GUILayout.Height(26f)))
                {
                    m.StartMission();
                    m.CompleteLifeRepair();
                    m.CompleteBioRepair();
                    m.CompletePowerRepair();   // 能源是最后一站，灯必须变冷白
                }
            }

            EditorGUILayout.Space(10f);
            EditorGUILayout.LabelField("舷窗（编辑期可直接验证）", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("关闭 0%", GUILayout.Height(26f))) m.RestoreShutters();
                if (GUILayout.Button("开一半 50%", GUILayout.Height(26f))) m.ApplyShutterProgress(0.5f);
                if (GUILayout.Button("全开 100%（18% 高度）", GUILayout.Height(26f))) m.ApplyShutterProgress(1f);
            }
            if (GUILayout.Button("把当前结果写回场景（Play 中修改后需要 Stop 再点）"))
                UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(
                    UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene());

            EditorGUILayout.Space(10f);
            if (m.shutters != null && m.shutters.Length > 0)
            {
                EditorGUILayout.LabelField("遮光板引用", EditorStyles.boldLabel);
                for (int i = 0; i < m.shutters.Length; i++)
                {
                    var s = m.shutters[i];
                    bool ok = s != null && s.board != null && s.closedMarker != null && s.openMarker != null;
                    EditorGUILayout.LabelField("  " + (s == null ? "-" : s.label),
                        ok ? "board / Closed / Open 均已绑定 ✔（轴 " + s.collapseAxis + "）" : "引用缺失 ✘");
                }
            }
            else
            {
                EditorGUILayout.HelpBox("遮光板引用为空，开窗会被跳过。请重新运行「① 一键搭建」或手动拖入。", MessageType.Warning);
            }

            EditorGUILayout.EndScrollView();
        }
    }
}