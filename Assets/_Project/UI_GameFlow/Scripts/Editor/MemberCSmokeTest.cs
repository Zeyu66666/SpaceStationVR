using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StarPatrol.UI.EditorTools
{
    /// <summary>
    /// 一键跑「两轮联调冒烟测试」：自动进入 Play，断言 P2（能源最后修要变冷白）、
    /// 两轮遮光板都真的开合、重置无残留，跑完由驱动自己退出编辑器并给出退出码。
    ///
    /// 注意：不能用阻塞循环等结果（会堵死 Player Loop，Play 永远推进不了），
    /// 所以这里只负责“打开场景 + 置标志 + 进 Play”就返回，收尾交给 StationMissionSmokeDriver。
    ///
    /// 菜单：星穹巡检官 / ⑦ 两轮联调冒烟测试
    /// 命令行：-executeMethod StarPatrol.UI.EditorTools.MemberCSmokeTest.BatchSmoke
    /// </summary>
    public static class MemberCSmokeTest
    {
        const string ScenePath = "Assets/_Project/UI_GameFlow/TestScene_C.unity";
        public const string ResultKey = "[C] SmokeResultPath";
        public const string ArmedKey = "[C] SmokeArmed";

        [MenuItem("星穹巡检官/⑦ 两轮联调冒烟测试（自动进 Play）", false, 30)]
        public static void RunFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Begin(Application.isBatchMode);
        }

        public static void BatchSmoke()
        {
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            Begin(true);
        }

        static void Begin(bool batch)
        {
            string resultPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/MemberCSmokeResult.txt"));
            if (File.Exists(resultPath)) File.Delete(resultPath);

            SessionState.SetString(ResultKey, resultPath);
            SessionState.SetBool(ArmedKey, batch);          // 只有批处理才自动退出，菜单模式留给人看
            EditorApplication.isPlaying = true;
        }
    }
}