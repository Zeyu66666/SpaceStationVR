using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StarPatrol.UI.EditorTools
{
    /// <summary>
    /// 一键跑「两轮联调冒烟测试」：自动进入 Play，断言 P2（能源最后修要变冷白）、
    /// 两轮遮光板都真的开合、重置无残留。
    ///
    /// 两个开关必须分开（评审 P3）：
    ///   Armed   —— 是否启动测试，菜单和命令行都置 true；
    ///   AutoQuit—— 跑完是否退出编辑器，只有批处理才置 true，菜单模式留着给人看。
    /// 不能用 Application.isBatchMode 当启动标志，普通编辑器里它是 false，驱动会直接跳过。
    ///
    /// 菜单：星穹巡检官 / ⑦ 两轮联调冒烟测试
    /// 命令行：-executeMethod StarPatrol.UI.EditorTools.MemberCSmokeTest.BatchSmoke
    /// </summary>
    public static class MemberCSmokeTest
    {
        const string ScenePath = "Assets/_Project/UI_GameFlow/TestScene_C.unity";

        public const string ArmedKey = "[C] SmokeArmed";        // 启动测试
        public const string AutoQuitKey = "[C] SmokeAutoQuit";  // 跑完退出编辑器
        public const string ResultPathKey = "[C] SmokeResultPath";

        [MenuItem("星穹巡检官/⑦ 两轮联调冒烟测试（自动进 Play）", false, 30)]
        public static void RunFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            OpenScene();
            Begin(autoQuit: false);
            Debug.Log("[C][SMOKE] 已进入 Play，测试跑完后结果会打印在 Console，不会自动退出编辑器。");
        }

        public static void BatchSmoke()
        {
            OpenScene();
            Begin(autoQuit: true);
        }

        static void OpenScene()
        {
            if (!File.Exists(ScenePath))
            {
                Debug.LogError("[C][SMOKE] 找不到 " + ScenePath + "，请先运行「① 一键搭建」");
                return;
            }
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ScenePath)
                EditorSceneManager.OpenScene(ScenePath);
        }

        static void Begin(bool autoQuit)
        {
            string resultPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/MemberCSmokeResult.txt"));
            if (File.Exists(resultPath)) File.Delete(resultPath);

            SessionState.SetString(ResultPathKey, resultPath);
            SessionState.SetBool(ArmedKey, true);        // 启动测试
            SessionState.SetBool(AutoQuitKey, autoQuit); // 只有批处理才自动退出
            EditorApplication.isPlaying = true;
        }

        /// <summary>
        /// 自检用：只置标志、不进 Play，验证“启动测试”和“跑完退出”确实是两个独立开关。
        /// 修复前用的是 Application.isBatchMode 当启动标志，普通编辑器里恒为 false，菜单点了不会跑。
        /// </summary>
        public static bool VerifyFlags(bool autoQuit, out string detail)
        {
            SessionState.SetBool(ArmedKey, true);
            SessionState.SetBool(AutoQuitKey, autoQuit);
            bool armed = SessionState.GetBool(ArmedKey, false);
            bool willQuit = SessionState.GetBool(AutoQuitKey, true);
            detail = "Armed=" + armed + "，AutoQuit=" + willQuit;
            SessionState.SetBool(ArmedKey, false);
            SessionState.SetBool(AutoQuitKey, false);
            return armed && willQuit == autoQuit;
        }
    }
}