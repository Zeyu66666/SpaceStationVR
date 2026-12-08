using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SpaceStationVR.MemberD.EditorTools
{
    /// <summary>
    /// 成员 D 的 Android 开发版打包入口：切平台 → 校验关键配置 → 打 Development Build。
    /// 产物：Builds/SpaceStationVR_Dev.apk（Builds/ 已被 .gitignore 屏蔽，不要提交）
    /// </summary>
    public static class AndroidDevBuild
    {
        const string BuildsDir = "Builds";
        const string ApkName = "SpaceStationVR_Dev.apk";
        const string MainScene = "Assets/_Project/Scenes/MainStation.unity";

        [MenuItem("Tools/Member D/⑪ 打包 Android Development Build", false, 11)]
        public static void BuildDev() => RunBuild(true);

        public static void BuildDevBatch() => RunBuild(false);

        static void RunBuild(bool interactive)
        {
            int exitCode = 1;

            try
            {
                Directory.CreateDirectory(BuildsDir);

                // ---- 1. 切平台 ----
                if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                {
                    Debug.Log("[AndroidDevBuild] 正在切换到 Android 平台（会重新导入资源，请耐心等待）…");
                    bool ok = EditorUserBuildSettings.SwitchActiveBuildTarget(
                        BuildTargetGroup.Android, BuildTarget.Android);

                    if (!ok)
                    {
                        Debug.LogError("[AndroidDevBuild] 切换 Android 平台失败：请确认已安装 Android Build Support。");
                        Finish(interactive, 1);
                        return;
                    }
                }

                // ---- 2. 校验关键配置 ----
                if (!ValidateSettings()) 
                {
                    Debug.LogWarning("[AndroidDevBuild] 有配置不达标，仍继续打包，请留意上面的警告。");
                }

                // ---- 3. 场景列表 ----
                var scenes = EnsureScenes();

                // ---- 4. 开发版选项 ----
                EditorUserBuildSettings.development = true;
                EditorUserBuildSettings.buildAppBundle = false;
                EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;

                string apkPath = Path.Combine(BuildsDir, ApkName);
                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = apkPath,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.Development,
                };

                Debug.Log($"[AndroidDevBuild] 开始打包 → {apkPath}");

                // ---- 5. 打包 ----
                BuildReport report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;

                if (summary.result == BuildResult.Succeeded)
                {
                    // summary.totalSize 含中间产物，这里按真实 APK 文件体积报告
                    double apkMb = File.Exists(apkPath)
                        ? new FileInfo(apkPath).Length / 1024.0 / 1024.0
                        : summary.totalSize / 1024.0 / 1024.0;

                    Debug.Log($"[AndroidDevBuild] ✅ 打包成功：{apkPath}");
                    Debug.Log($"[AndroidDevBuild] 耗时 {summary.totalTime.TotalMinutes:F1} 分钟，APK 体积 {apkMb:F1} MB，" +
                              $"错误 {summary.totalErrors}，警告 {summary.totalWarnings}");
                    WriteBuildNote(apkPath, apkMb, summary.totalTime.TotalMinutes);
                    exitCode = 0;
                }
                else
                {
                    Debug.LogError($"[AndroidDevBuild] ❌ 打包失败：{summary.result}，" +
                                   $"错误 {summary.totalErrors}，详见上方日志");
                    foreach (var step in report.steps)
                    {
                        if (step.messages == null) continue;
                        foreach (var msg in step.messages)
                        {
                            if (msg.type == LogType.Error || msg.type == LogType.Exception)
                                Debug.LogError($"[{step.name}] {msg.content}");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[AndroidDevBuild] 打包异常：" + e);
            }

            Finish(interactive, exitCode);
        }

        static void Finish(bool interactive, int code)
        {
            if (!interactive) EditorApplication.Exit(code);
        }

        /// <summary>打包前把会直接导致真机白屏/黑屏的项检查一遍。</summary>
        static bool ValidateSettings()
        {
            bool ok = true;

            // 脚本后端 / 架构
            var backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android);
            if (backend != ScriptingImplementation.IL2CPP)
            {
                Debug.LogWarning($"[AndroidDevBuild] 脚本后端是 {backend}，ARM64 需要 IL2CPP，已自动修正。");
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            }

            var arch = PlayerSettings.Android.targetArchitectures;
            if ((arch & AndroidArchitecture.ARM64) == 0)
            {
                Debug.LogWarning($"[AndroidDevBuild] CPU 架构是 {arch}，Pico 需要 ARM64，已自动修正。");
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            }

            // 颜色空间
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                Debug.LogWarning("[AndroidDevBuild] 颜色空间不是 Linear，已自动修正。");
                PlayerSettings.colorSpace = ColorSpace.Linear;
            }

            // PICO 立体渲染
            string picoSettings = "Assets/XR/Settings/PXR_Settings.asset";
            if (File.Exists(picoSettings))
            {
                string yaml = File.ReadAllText(picoSettings);
                var m = System.Text.RegularExpressions.Regex.Match(yaml, @"stereoRenderingModeAndroid:\s*(-?\d+)");
                int mode = m.Success ? int.Parse(m.Groups[1].Value) : -1;
                if (mode != 1 && mode != 2)
                {
                    Debug.LogWarning($"[AndroidDevBuild] PICO 立体渲染是 {mode}（非 Multiview），真机帧率会腰斩。");
                    ok = false;
                }
            }

            // 构建场景
            if (!File.Exists(MainScene))
            {
                Debug.LogError("[AndroidDevBuild] 主场景不存在：" + MainScene);
                ok = false;
            }

            // 图形 API
            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            Debug.Log("[AndroidDevBuild] 图形 API 顺序：" + string.Join(" → ", apis));

            return ok;
        }

        static string[] EnsureScenes()
        {
            var scenes = EditorBuildSettings.scenes;
            if (scenes == null || scenes.Length == 0)
            {
                Debug.LogWarning("[AndroidDevBuild] 构建场景列表为空，已加入主场景。");
                EditorBuildSettings.scenes = new[]
                {
                    new EditorBuildSettingsScene(MainScene, true),
                };
                return new[] { MainScene };
            }

            var list = new System.Collections.Generic.List<string>();
            foreach (var s in scenes)
            {
                if (s.enabled) list.Add(s.path);
            }

            return list.ToArray();
        }

        static void WriteBuildNote(string apkPath, double mb, double minutes)
        {
            try
            {
                var fi = new FileInfo(apkPath);
                string note = "# Android Development Build 记录\n\n"
                    + $"- 时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n"
                    + $"- 产物：`{apkPath}`\n"
                    + $"- 体积：{mb:F1} MB（{fi.Length} 字节）\n"
                    + $"- 打包耗时：{minutes:F1} 分钟\n"
                    + $"- Unity：{Application.unityVersion}\n"
                    + $"- 脚本后端：IL2CPP / ARM64\n"
                    + $"- 场景：{string.Join(", ", EnsureScenes())}\n"
                    + "- 说明：APK 被 .gitignore 屏蔽，不要提交；如需分发请走 GitHub Releases。\n";

                File.WriteAllText("Docs/_last_android_build.md", note);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AndroidDevBuild] 写构建记录失败：" + e.Message);
            }
        }
    }
}